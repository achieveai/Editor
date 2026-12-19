# Third-party files the dev pages load

The editor itself ships no third-party JavaScript: a host page loads these libraries and gives the editor renderers
(ADR-0011). The dev pages (`Editor.Demo`) are such a host, and these copies are theirs. They are served by
`Editor.Demo.Host` under `/js/` and are never packed.

| File | What | Licence file |
|---|---|---|
| `purify.min.js` | DOMPurify, cleans the equation renderer's output | `purify.LICENSE.txt` |
| `awb-richtext.js` | `window.awbRichText`: Marked, marked-highlight, DOMPurify, highlight.js and KaTeX 0.18.7 in one bundle; the pages use it for KaTeX (equations) | `katex-0.18.7.LICENSE.txt`, `marked.LICENSE.md`, `marked-highlight-2.2.4.LICENSE.txt`, `highlight-11.11.1.LICENSE.txt` |
| `smiles-drawer-2.4.1.mjs` | smiles-drawer, draws a SMILES structure as SVG | `smiles-drawer-2.4.1.LICENSE.md` |

`awb-richtext.js` is a copy of the bundle AgentWorkBench builds (its `scripts/awb-richtext`, esbuild over the pinned
packages in its `package.json`) at AgentWorkBench commit `1c7831d8`. Replace it by copying a newer build; nothing of
the editor depends on its other parts. `awb-math.js` (UnicodeMath, built from `awb-math/`) is the editor's own and
lives in `Editor.Control/wwwroot/js/`.
