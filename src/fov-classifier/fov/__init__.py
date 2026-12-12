import json
import math
from pathlib import Path
from time import perf_counter

import cv2

from .candidates import select
from .classify import summarize
from .rotation import background_pair, fit
from .tracking import track_pair
from .video import AnalysisError, FrameCadence, Timings, active_frames, feature_mask, video_frames

__all__ = ["AnalysisError", "analyze"]


def load_settings(config):
    settings = json.loads(Path(__file__).with_name("settings.json").read_text(encoding="utf-8"))
    if config is not None:
        with Path(config).open(encoding="utf-8") as source:
            overrides = json.load(source)
        if not isinstance(overrides, dict) or overrides.keys() - settings.keys():
            raise ValueError("지원하지 않는 설정 항목입니다.")
        settings.update(overrides)
    boundaries = settings["boundaries"]
    if (len(boundaries) != 4 or not all(0 < x < 180 for x in boundaries)
            or any(a >= b for a, b in zip(boundaries, boundaries[1:]))):
        raise ValueError("분류 경계는 0°와 180° 사이의 오름차순 각도 4개여야 합니다.")
    masks = settings["masks"]
    if any(len(mask) != 4 or not (0 <= mask[0] < mask[2] <= 1 and 0 <= mask[1] < mask[3] <= 1)
           for mask in masks):
        raise ValueError("마스크는 0~1 범위의 [왼쪽, 위, 오른쪽, 아래] 좌표여야 합니다.")
    radius = settings["mode_radius_degrees"]
    if not math.isfinite(radius) or not 0 < radius < 180:
        raise ValueError("모드 반경은 0°보다 크고 180°보다 작아야 합니다.")
    if not .5 < settings["minimum_mode_share"] <= 1:
        raise ValueError("대표 모드의 최소 가중치 비중은 0.5보다 크고 1 이하여야 합니다.")
    minimum = settings["minimum_segments"]
    if type(minimum) is not int or not 1 <= minimum <= 6:
        raise ValueError("최소 유효 구간 개수는 1~6 사이의 정수여야 합니다.")
    return settings


def analyze(path, *, config=None, timings=None):
    """Return one Korean HFOV label or raise AnalysisError."""
    return _analyze_result(path, config=config, timings=timings).label


def _analyze_result(path, *, config=None, timings=None, probe_warp=False):
    path = Path(path)
    if not path.is_file():
        raise AnalysisError("입력 영상 파일을 찾을 수 없습니다.")
    timings = timings if timings is not None else Timings()
    frames = video_frames(path, timings)
    try:
        return _analyze_frames(frames, config=config, timings=timings, probe_warp=probe_warp)
    finally:
        frames.close()


def _analyze_frames(frames, *, config=None, timings=None, probe_warp=False):
    try:
        settings = load_settings(config)
        return _analyze(frames, settings, timings if timings is not None else Timings(), probe_warp=probe_warp)
    except (OSError, TypeError, ValueError, cv2.error) as error:
        raise AnalysisError(str(error)) from error


def _analyze(frames, settings, timings, *, probe_warp=False):
    masks = settings["masks"]
    estimates = []
    for window in select(active_frames(frames), masks, timings):
        shape, pairs, lost_tracks = segment(window, 5, masks, timings)
        began = perf_counter()
        estimate = fit(shape, pairs, probe_warp=probe_warp)
        timings.fitting += perf_counter() - began
        if estimate is None and lost_tracks:
            shape, pairs, _ = segment(window, 10, masks, timings)
            began = perf_counter()
            estimate = fit(shape, pairs, probe_warp=probe_warp)
            timings.fitting += perf_counter() - began
        if estimate is not None:
            estimates.append(estimate)
    return summarize(estimates, settings)


def segment(frames, rate, masks, timings):
    cadence = FrameCadence(rate)
    previous, shape, pairs = None, None, []
    attempted = lost = 0
    for timestamp, gray in frames:
        if not cadence.take(timestamp):
            continue
        if gray.shape != shape:
            previous, shape = None, gray.shape
            mask = feature_mask(shape, masks)
            pairs.clear()
        if previous is not None:
            began = perf_counter()
            raw = track_pair(previous, gray, mask)
            attempted += 1
            lost += raw is None or len(raw[0]) < 24
            pair = background_pair(raw, shape)
            timings.tracking += perf_counter() - began
            if pair is not None:
                pairs.append(pair)
        previous = gray
    return shape, pairs, attempted > 0 and lost / attempted >= .3
