# awb-math build source

Builds `Editor.Control/wwwroot/js/awb-math.js` (`window.awbMath`): Word's linear math format (UnicodeMath) to
MathML and back, for the editor's equation popover. The editor loads it the first time an equation opens
(`Editor.Control/View/EquationMath.cs`), from the folder that serves `awb-richtext.js`; no page tags it.

It bundles one library, [unicodemathml](https://github.com/MurrayIII/UnicodeMathML) 1.0.7 (MIT, licence in
`Editor.Control/wwwroot/js/unicodemathml-1.0.7.LICENSE.txt`):

- `awbMath.toMathML(text)`: `convertUnicodeMathToMathML(text, { displaystyle: false })`.
- `awbMath.toUnicodeMath(mathml)`: `MathMLtoUnicodeMath(mathml)`. The package keeps this function private, so
  `build.mjs` appends one line to the package's `unicodemathml.js` as esbuild loads it:
  `module.exports.MathMLtoUnicodeMath = MathMLtoUnicodeMath;`. Nothing else in the package changes.

The LaTeX is not made here: Core's `Editor.Core/Formats/MathTex.cs` turns the MathML into LaTeX in C#, so it is
tested on .NET and in the browser alike. `mathml-to-latex` was tried and left out: it writes math italic letters as
they are (`𝛼` instead of `\alpha`) and spells `sin` as `s i n`.

## Rebuild

```powershell
cd src\Client\Editor\awb-math
npm install
npm run build
```

Every dependency is pinned to an exact version in `package.json`; change a pin deliberately and commit the rebuilt
bundle with it. The editor's `.gitignore` ignores `node_modules/`.

## Build check (2026-12-11)

esbuild 0.27.2, unicodemathml 1.0.7: 176,621 bytes minified, 48,066 bytes gzip -9.
