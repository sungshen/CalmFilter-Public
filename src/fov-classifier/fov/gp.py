"""Exact Gaussian process regression for scalar HFOV residuals, in degrees."""

import os
from dataclasses import dataclass, field
from pathlib import Path
from tempfile import NamedTemporaryFile
from zipfile import BadZipFile

import numpy as np

from .classify import FEATURE_NAMES, FEATURE_VERSION


MODEL_FORMAT = 1
SELECTIVE_MODEL_FORMAT = 2
HORIZONTAL_WARP_CALIBRATION = "horizontal-cubic-v1"


def _squared_distances(left, right):
    distances = (
        np.sum(left * left, axis=1)[:, None]
        + np.sum(right * right, axis=1)[None, :]
        - 2 * (left @ right.T)
    )
    return np.maximum(distances, 0.0)


def _covariance(distances, length_scale, signal_std):
    return signal_std**2 * np.exp(-0.5 * distances / length_scale**2)


def _forward_solve(triangle, values):
    solution = np.empty_like(values)
    for index, row in enumerate(triangle):
        solution[index] = (values[index] - row[:index] @ solution[:index]) / row[index]
    return solution


def _weights(cholesky, whitened):
    return _forward_solve(cholesky.T[::-1, ::-1], whitened[::-1])[::-1]


def _factor(distances, targets, length_scale, signal_std, noise_std):
    matrix = _covariance(distances, length_scale, signal_std)
    matrix.flat[:: len(matrix) + 1] += noise_std**2
    cholesky = np.linalg.cholesky(matrix)
    whitened = _forward_solve(cholesky, targets)
    return cholesky, whitened


def _training_arrays(features, targets):
    features = np.asarray(features, dtype=np.float64)
    targets = np.asarray(targets, dtype=np.float64)
    if features.ndim != 2 or features.shape[0] < 2 or features.shape[1] != len(FEATURE_NAMES):
        raise ValueError(f"GP requires at least two rows of {len(FEATURE_NAMES)} features.")
    if targets.shape != (features.shape[0],):
        raise ValueError("GP requires one scalar residual per feature row.")
    if not np.isfinite(features).all() or not np.isfinite(targets).all():
        raise ValueError("GP training values must be finite.")
    return features, targets


@dataclass
class ResidualGP:
    center: np.ndarray
    scale: np.ndarray
    training_features: np.ndarray
    residuals: np.ndarray
    length_scale: float
    signal_std: float
    noise_std: float
    _cholesky: np.ndarray = field(repr=False)
    _alpha: np.ndarray = field(repr=False)
    calibration: str = ""

    @property
    def prior_std(self):
        return float(np.hypot(self.signal_std, self.noise_std))

    def predict(self, features):
        """Return posterior mean residual and predictive standard deviation in degrees."""
        features = np.asarray(features, dtype=np.float64)
        if features.shape != self.center.shape or not np.isfinite(features).all():
            raise ValueError("GP input has an unexpected feature count or a nonfinite value.")
        normalized = (features - self.center) / self.scale
        distances = _squared_distances(self.training_features, normalized[None, :])[:, 0]
        covariance = _covariance(distances, self.length_scale, self.signal_std)
        whitened = _forward_solve(self._cholesky, covariance)
        latent_variance = max(0.0, self.signal_std**2 - float(whitened @ whitened))
        return float(covariance @ self._alpha), float(np.sqrt(latent_variance + self.noise_std**2))

    def save(self, path):
        """Write a versioned model artifact atomically as a NumPy archive."""
        destination = Path(path)
        with NamedTemporaryFile(dir=destination.parent, delete=False) as output:
            temporary = Path(output.name)
            try:
                np.savez_compressed(
                    output,
                    format_version=SELECTIVE_MODEL_FORMAT if self.calibration else MODEL_FORMAT,
                    feature_version=FEATURE_VERSION,
                    feature_names=FEATURE_NAMES,
                    center=self.center,
                    scale=self.scale,
                    training_features=self.training_features,
                    residuals=self.residuals,
                    length_scale=self.length_scale,
                    signal_std=self.signal_std,
                    noise_std=self.noise_std,
                    calibration=self.calibration,
                )
                output.close()
                os.replace(temporary, destination)
            finally:
                temporary.unlink(missing_ok=True)


def fit(features, residuals):
    """Fit a zero-mean residual GP and choose covariance settings by marginal likelihood."""
    features, residuals = _training_arrays(features, residuals)
    center = features.mean(axis=0)
    scale = features.std(axis=0)
    scale = np.where(scale > 1e-12, scale, 1.0)
    normalized = (features - center) / scale
    distances = _squared_distances(normalized, normalized)
    signal_std = max(1.0, float(np.sqrt(np.mean(residuals**2))))
    typical_length = np.sqrt(features.shape[1])
    best = None
    for length_scale in typical_length * np.array([0.5, 1.0, 2.0, 4.0]):
        for noise_std in sorted({max(0.25, signal_std * fraction) for fraction in (0.1, 0.3, 0.6, 1.0)}):
            cholesky, whitened = _factor(distances, residuals, length_scale, signal_std, noise_std)
            loss = 0.5 * (whitened @ whitened) + np.log(np.diag(cholesky)).sum()
            if best is None or loss < best[0]:
                best = loss, length_scale, noise_std, cholesky, whitened

    _, length_scale, noise_std, cholesky, whitened = best
    alpha = _weights(cholesky, whitened)
    return ResidualGP(center, scale, normalized, residuals, length_scale, signal_std, noise_std, cholesky, alpha)


def load(path):
    """Load an artifact from fit() and rebuild its cached matrix factorization."""
    try:
        with np.load(path, allow_pickle=False) as archive:
            version = archive["format_version"].item()
            if version not in (MODEL_FORMAT, SELECTIVE_MODEL_FORMAT):
                raise ValueError("Unsupported GP model format.")
            if (archive["feature_version"].item() != FEATURE_VERSION
                    or not np.array_equal(archive["feature_names"], FEATURE_NAMES)):
                raise ValueError("GP model features do not match this classifier.")
            features, residuals = _training_arrays(archive["training_features"], archive["residuals"])
            center = np.asarray(archive["center"], dtype=np.float64)
            scale = np.asarray(archive["scale"], dtype=np.float64)
            length_scale = float(archive["length_scale"].item())
            signal_std = float(archive["signal_std"].item())
            noise_std = float(archive["noise_std"].item())
            calibration = archive["calibration"].item() if "calibration" in archive else ""
            required_calibration = HORIZONTAL_WARP_CALIBRATION if version == SELECTIVE_MODEL_FORMAT else ""
            if calibration != required_calibration:
                raise ValueError("Unsupported GP calibration for this model format.")
    except (KeyError, TypeError, EOFError, BadZipFile) as error:
        raise ValueError("Invalid GP model archive.") from error
    if center.shape != features.shape[1:] or scale.shape != center.shape:
        raise ValueError("Invalid GP feature normalization dimensions.")
    if not np.isfinite(center).all() or not np.isfinite(scale).all() or not (scale > 0).all():
        raise ValueError("Invalid GP feature normalization.")
    parameters = np.array([length_scale, signal_std, noise_std])
    if not np.isfinite(parameters).all() or not (parameters > 0).all():
        raise ValueError("Invalid GP covariance parameters.")
    cholesky, whitened = _factor(_squared_distances(features, features), residuals, length_scale, signal_std, noise_std)
    alpha = _weights(cholesky, whitened)
    return ResidualGP(center, scale, features, residuals, length_scale, signal_std, noise_std, cholesky, alpha, calibration)
