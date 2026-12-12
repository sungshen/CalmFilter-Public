from bisect import bisect_right
from dataclasses import dataclass

from .rotation import ESTIMATE_FEATURE_NAMES, WarpEvidence
from .video import AnalysisError

LABELS = ("매우 좁음", "좁음", "보통", "넓음", "매우 넓음")
FEATURE_VERSION = "lk-rotation-features-v1"
FEATURE_NAMES = ("baseline_hfov_degrees", "mode_share", "mode_segment_count", *ESTIMATE_FEATURE_NAMES)


class InsufficientRotation(AnalysisError):
    """The video yielded too little consistent rotation for an estimate."""


@dataclass(frozen=True)
class Classification:
    label: str
    degrees: float
    confidence: float
    features: tuple[float, ...] = ()
    warp_evidence: WarpEvidence | None = None


def label_for_degrees(degrees, settings):
    return LABELS[bisect_right(settings["boundaries"], degrees)]


def summarize(estimates, settings):
    if len(estimates) < settings["minimum_segments"]:
        raise InsufficientRotation("유효한 회전 구간이 부족합니다.")
    estimates = sorted(estimates, key=lambda estimate: estimate.degrees)
    radius = settings["mode_radius_degrees"]
    groups = [tuple(i for i, item in enumerate(estimates)
                    if abs(item.degrees - center.degrees) <= radius)
              for center in estimates]
    weight = lambda group: sum(estimates[i].weight for i in group)
    mode = max(groups, key=weight)
    total = sum(item.weight for item in estimates)
    mode_weight = weight(mode)
    mode_share = mode_weight / total
    if mode_share < settings["minimum_mode_share"]:
        raise InsufficientRotation("영상의 대표 수평 시야각을 결정할 수 없습니다.")
    # Segment weight rewards well-spread matches and a small reprojection error.
    fit_quality = mode_weight / len(mode)
    confidence = min(1.0, max(0.0, mode_share * fit_quality))
    remaining = mode_weight / 2
    for i in mode:
        remaining -= estimates[i].weight
        if remaining <= 0:
            degrees = estimates[i].degrees
            features = ()
            if all(estimates[j].features for j in mode):
                fit_features = tuple(
                    sum(estimates[j].features[k] * estimates[j].weight for j in mode) / mode_weight
                    for k in range(len(ESTIMATE_FEATURE_NAMES))
                )
                features = (float(degrees), mode_share, float(len(mode)), *fit_features)
            evidence = [(estimates[j].warp_evidence, estimates[j].weight) for j in mode]
            warp_evidence = None
            if all(probe is not None for probe, _ in evidence):
                warp_evidence = WarpEvidence(*(
                    sum(getattr(probe, name) * weight for probe, weight in evidence) / mode_weight
                    for name in ("gain", "reverse_gain", "angle_shift")
                ))
            return Classification(label_for_degrees(degrees, settings), degrees, confidence, features, warp_evidence)
    raise AssertionError("Weighted median requires positive weights")


def classify(estimates, settings):
    return summarize(estimates, settings).label
