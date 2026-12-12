"""Machine-readable interface used by WindowRecorder."""

import argparse
import json
import sys

from . import AnalysisError, _analyze_frames, _analyze_result, load_settings
from .classify import InsufficientRotation
from .video import pipe_frames

MODEL_VERSION = "shared-rotation-v1"


def main(argv=None):
    parser = argparse.ArgumentParser()
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("video", nargs="?")
    source.add_argument("--frames", action="store_true")
    parser.add_argument("--config")
    parser.add_argument("--gp-model")
    args = parser.parse_args(argv)
    version, uncertainty = MODEL_VERSION, None
    input_options = {"config": args.config}
    try:
        if args.gp_model:
            from .gp import HORIZONTAL_WARP_CALIBRATION, load
            from .gp_workflow import MODEL_VERSION as GP_VERSION, correct

            model = load(args.gp_model)
            if model.calibration == HORIZONTAL_WARP_CALIBRATION:
                input_options["probe_warp"] = True
        if args.frames:
            result = _analyze_frames(pipe_frames(sys.stdin.buffer), **input_options)
        else:
            result = _analyze_result(args.video, **input_options)
        if args.gp_model:
            result, uncertainty = correct(result, model, load_settings(args.config))
            if uncertainty is not None:
                version = GP_VERSION
    except InsufficientRotation as error:
        payload = {"status": "insufficient", "message": str(error)}
    except (AnalysisError, OSError, ValueError) as error:
        print(f"fov: {error}", file=sys.stderr)
        return 1
    else:
        payload = {
            "status": "ok",
            "label": result.label,
            "score": result.degrees,
            "modelVersion": version,
            "confidence": result.confidence,
        }
    if uncertainty is not None:
        payload["uncertaintyDegrees"] = uncertainty
    print(json.dumps(payload, allow_nan=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
