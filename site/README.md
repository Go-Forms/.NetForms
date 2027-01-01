# NetForms website

GitHub Pages serves the [English](https://go-forms.github.io/.NetForms/) and
[Russian](https://go-forms.github.io/.NetForms/ru/) versions. The Pages workflow builds the
site when files in `site/` or `docs/` change on `main`.

## Build and preview

Run these commands from the repository root with Node.js 22 and npm.

```sh
npm --prefix site ci
npm --prefix site run build
python -m http.server 8000 --bind 127.0.0.1 --directory _site
```

Open [English docs](http://127.0.0.1:8000/docs/) or [Russian docs](http://127.0.0.1:8000/ru/docs/).
The build recreates `_site/`. Its `postbuild` step checks relative links, heading anchors and command parity.

## Sources

- `index.html`, `ru/index.html` and `assets/` contain the landing pages, screenshots and shared styles.
- [English commands](../docs/README.md) and [Russian commands](../docs/ru/README.md) become the documentation overview pages. Keep the commands in the same order and the `<!-- api-coverage -->` marker in both files.
- `build.mjs` inserts the API counts from [coverage.json](../docs/api/coverage.json). The build fails if the totals disagree with the individual assemblies. Follow the [API comparison instructions](../docs/api/README.md) to refresh the numbers.
- The other Markdown guides keep their existing URLs. Register new pages in `sections` in `build.mjs`. Generated namespace pages in `docs/api/` are picked up automatically.
