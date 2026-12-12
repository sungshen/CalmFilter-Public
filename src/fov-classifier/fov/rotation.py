from dataclasses import dataclass

import cv2
import numpy as np


ESTIMATE_FEATURE_NAMES = (
    "coverage_fraction",
    "valid_pair_fraction",
    "median_match_count",
    "reprojection_mean_per_width",
    "reprojection_p85_per_width",
    "max_quadrant_bias_per_width",
    "pair_angle_mad_degrees",
    "quadratic_flow_ratio",
)


@dataclass(frozen=True)
class WarpEvidence:
    gain: float
    reverse_gain: float
    angle_shift: float


@dataclass
class Estimate:
    degrees: float
    weight: float
    features: tuple[float, ...] = ()
    warp_evidence: WarpEvidence | None = None


def background_pair(pair, shape):
    if pair is None or len(pair[0]) < 24:
        return None
    source, target = pair
    height, width = shape
    _, mask = cv2.findHomography(source, target, cv2.RANSAC, max(1.2, width * .003))
    if mask is None:
        return None
    good = mask.ravel().astype(bool)
    if good.sum() < 24 or good.mean() < .65:
        return None
    source, target = source[good], target[good]
    if np.ptp(source[:, 0]) < .58 * width or np.ptp(source[:, 1]) < .42 * height:
        return None
    if abs(np.median(target[:, 0] - source[:, 0])) < .009 * width:
        return None
    return source, target


def fit(shape, pairs, *, probe_warp=False):
    if len(pairs) < 3:
        return None
    height, width = shape
    center = np.array([(width - 1) / 2, (height - 1) / 2])
    pairs = [(source - center, target - center) for source, target in pairs]
    coverage = [np.ptp(source[:, 0]) * np.ptp(source[:, 1]) / (width * height)
                for source, _ in pairs]

    def evaluate(degrees):
        return rotation_errors(width, pairs, degrees)

    coarse = np.arange(30., 156., 3.)
    coarse_losses = np.array([evaluate(degrees)[0] for degrees in coarse])
    weights = np.array(coverage)
    best = coarse[np.argmin(coarse_losses @ weights)]
    fine = np.arange(max(30., best - 3.), min(153., best + 3.) + .01, .25)
    degrees = min(fine, key=lambda value: evaluate(value)[0] @ weights)
    losses, residuals = evaluate(degrees)
    error = float(np.average(losses, weights=weights))
    if not 35 <= degrees <= 148 or error > max(.7, .0025 * width):
        return None
    for offset in (-6, 6):
        neighboring = evaluate(degrees + offset)[0]
        if np.average(neighboring, weights=weights) - error < max(.08, .00015 * width):
            return None
    pair_degrees = coarse[np.argmin(coarse_losses, axis=0)]
    consistent = np.abs(pair_degrees - degrees) <= 9
    threshold = max(1., .003 * width)
    accepted = []
    residual_scales = []
    for index, (source, _) in enumerate(pairs):
        residual = residuals[index]
        if not consistent[index] or residual is None:
            continue
        p85, quadrant_bias = spatial_residuals(source, residual)
        if p85 <= 2 * threshold and quadrant_bias <= threshold:
            accepted.append(index)
            residual_scales.append((p85, quadrant_bias))
    if len(accepted) < max(3, np.ceil(.7 * len(pairs))):
        return None

    coverage = float(weights[accepted].mean())
    accepted_angles = pair_degrees[accepted]
    p85_errors, quadrant_biases = zip(*residual_scales)
    features = (
        coverage,
        len(accepted) / len(pairs),
        float(np.median([len(pairs[i][0]) for i in accepted])),
        error / width,
        float(np.median(p85_errors)) / width,
        max(quadrant_biases) / width,
        float(np.median(np.abs(accepted_angles - np.median(accepted_angles)))),
        float(np.median([quadratic_flow_ratio(*pairs[i], width) for i in accepted])),
    )
    warp_evidence = None
    if probe_warp:
        warp_evidence = probe_horizontal_warp(
            width, [pairs[i] for i in accepted], weights[accepted], degrees)
    return Estimate(float(degrees), coverage / (1 + error), features, warp_evidence)


def rotation_errors(width, pairs, degrees):
    focal = width / (2 * np.tan(np.deg2rad(degrees / 2)))
    losses, residuals = [], []
    for source, target in pairs:
        a = rays(source, focal)
        b = rays(target, focal)
        u, _, vh = np.linalg.svd(a.T @ b)
        u[:, -1] *= np.linalg.det(u @ vh)
        projected = a @ (u @ vh)
        if np.any(projected[:, 2] <= 1e-6):
            losses.append(1000.)
            residuals.append(None)
            continue
        error = projected[:, :2] * (focal / projected[:, 2:]) - target
        distance = np.linalg.norm(error, axis=1)
        losses.append(np.mean(np.minimum(distance, width * .012)))
        residuals.append(error)
    return np.array(losses), residuals


def probe_horizontal_warp(width, pairs, weights, degrees):
    """Compare signed horizontal cubic dewarping on the same accepted tracks."""
    candidates = np.unique(np.clip(degrees + np.arange(-16., 17., 2.), 35., 148.))

    def dewarp(points, amount):
        corrected = points.copy()
        x = 2 * points[:, 0] / width
        corrected[:, 0] *= 1 - amount + amount * x * x
        return corrected

    def best_fit(amount):
        trial_pairs = [(dewarp(source, amount), dewarp(target, amount)) for source, target in pairs] if amount else pairs
        return min((float(np.average(rotation_errors(width, trial_pairs, angle)[0], weights=weights)), angle)
                   for angle in candidates)

    original_loss, original_angle = best_fit(0.)
    forward_loss, forward_angle = best_fit(.04)
    reverse_loss, _ = best_fit(-.04)
    if original_loss <= 1e-9:
        return None
    return WarpEvidence(1 - forward_loss / original_loss, 1 - reverse_loss / original_loss,
                        float(forward_angle - original_angle))



def rays(points, focal):
    vectors = np.column_stack((points, np.full(len(points), focal)))
    return vectors / np.linalg.norm(vectors, axis=1, keepdims=True)


def spatial_residuals(source, residual):
    p85 = float(np.quantile(np.linalg.norm(residual, axis=1), .85))
    max_bias = 0.
    for x in (-1, 1):
        for y in (-1, 1):
            region = residual[(x * source[:, 0] > 0) & (y * source[:, 1] > 0)]
            if len(region) >= 6:
                max_bias = max(max_bias, float(np.linalg.norm(np.median(region, axis=0))))
    return p85, max_bias


def quadratic_flow_ratio(source, target, width):
    # x is expressed as a fraction of the half-width. For small, pure yaw
    # the quadratic coefficient divided by the offset is tan(HFOV / 2)^2.
    x = 2 * source[:, 0] / width
    horizontal = target[:, 0] - source[:, 0]
    design = np.column_stack((np.ones(len(x)), x * x))
    offset, curvature = np.linalg.lstsq(design, horizontal, rcond=None)[0]
    errors = np.abs(horizontal - design @ (offset, curvature))
    cutoff = max(.25, 2.5 * np.median(errors))
    weights = np.sqrt(cutoff / np.maximum(errors, cutoff))
    offset, curvature = np.linalg.lstsq(design * weights[:, None], horizontal * weights, rcond=None)[0]
    # Guard against unstable ratios when motion near the center is tiny.
    denominator = np.copysign(max(abs(offset), .1 * abs(np.median(horizontal)), 1e-6), offset)
    return float(np.clip(curvature / denominator, -5., 10.))
