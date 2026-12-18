// Builds Editor.Control/wwwroot/js/awb-math.js. See README.md.
// unicodemathml keeps its MathML reader (MathMLtoUnicodeMath) private: this build appends one export line to
// the package's own file, so the editor can reopen an equation in Word's linear form.
import { build } from 'esbuild';
import { readFile } from 'node:fs/promises';

const exportReader = {
  name: 'export-mathml-reader',
  setup(b) {
    b.onLoad({ filter: /unicodemathml[\\/]unicodemathml\.js$/ }, async args => ({
      contents: (await readFile(args.path, 'utf8')) + '\nmodule.exports.MathMLtoUnicodeMath = MathMLtoUnicodeMath;\n',
      loader: 'js',
    }));
  },
};

await build({
  entryPoints: ['entry.js'],
  bundle: true,
  minify: true,
  format: 'iife',
  target: 'es2020',
  legalComments: 'none',
  outfile: '../Editor.Control/wwwroot/js/awb-math.js',
  plugins: [exportReader],
});
