# Build the CSE406 report

[Documentation index](../README.md) · [Built report PDF](Calm_Filter_CSE406.pdf)

The report sources live in this directory. Keep the TeX files, the bibliographic entries in the source, and the `ui/` images together. In Overleaf, set `main.tex` as the root document and select XeLaTeX. With Tectonic, compile from this directory.

```sh
tectonic -X compile main.tex
```

The report records the submitted implementation and experiments. For the current application UI and the 105° demo walkthrough, see the [user guide](../USER_GUIDE.md).
