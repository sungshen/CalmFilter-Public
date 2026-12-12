namespace ControlCenterCli;

internal static class ControlCenterCommandHelp
{
    internal const string Text = """
        ControlCenterCli <command> [--option value ...]

        App and target windows
          status
          list-target-windows
          refresh-target-windows
          select-target-window --window-handle 0x123456
          clear-target-window
          close-control-center

        Corrections
          set-all-corrections --enabled true|false
          set-display-correction --enabled true|false
          set-mouse-correction --enabled true|false
          set-fov-correction --enabled true|false
          list-color-modes
          configure-display-correction [--brightness-strength 0..100] [--dark-threshold 0..255]
              [--color-mode INDEX] [--color-stimulation-reduction 0..100] [--show-reference-point true|false]
          configure-mouse-correction [--maximum-speed 50..20000] [--sensitivity-percent 10..300] [--smoothing-percent 0..100]
          configure-fov-correction [--zoom 0..100] [--warp-enabled true|false] [--vignette-enabled true|false]
              [--stabilization-enabled true|false] [--warp-sharpness 0..100] [--max-restriction-percent 0..60]
              [--full-effect-speed 300..6000] [--base-vignette-percent 0..30] [--movement-keys-enabled true|false]

        Recording and video analysis
          configure-recording [--include-cursor true|false] [--capture-visible-region true|false]
          start-recording --output-mp4 PATH [--overwrite true|false]
          pause-recording
          resume-recording
          stop-recording
          analyze-video --video PATH [--output-analysis-json PATH]
          cancel-analysis
          open-analysis-report --analysis-json PATH
          show-latest-analysis
          save-latest-analysis --output-analysis-json PATH
          list-saved-analysis-reports
          compare-video-stabilization --video PATH
          cancel-stabilization-comparison
          open-latest-analysis-video

        Auto-fit and settings
          apply-auto-fit --analysis-json PATH [--analysis-json PATH ...]
          list-auto-fit-reports
          clear-auto-fit
          save-correction-settings [--settings-json PATH]
          load-correction-settings [--settings-json PATH]
          export-correction-settings-hex
          import-correction-settings-hex --hex VALUE
          undo-settings
          redo-settings

        Panel, quick filters, and emergency curtain
          open-panel --panel corrections|recording|auto-fit|data|assistant
          close-panel
          set-panel-expanded --expanded true|false
          set-correction-section-expanded --section display|mouse|fov --expanded true|false
          move-control-center --left X --top Y
          minimize-control-center
          restore-control-center
          open-quick-filter-wheel [--window-handle 0x123456]
          close-quick-filter-wheel
          toggle-quick-filter --filter display|mouse|fov
          show-developer-graph
          hide-developer-graph
          open-local-data-folder
          open-test-videos-folder
          show-emergency-curtain
          hide-emergency-curtain

        Quote paths containing spaces. Supply at least one option to each configure command.
        """;
}
