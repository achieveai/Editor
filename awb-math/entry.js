// window.awbMath: Word's linear format (UnicodeMath) to MathML and back, for the editor's equation popover.
// The editor (Editor.Control MathLinear) turns the MathML into LaTeX itself, in C#.
import { convertUnicodeMathToMathML, MathMLtoUnicodeMath } from 'unicodemathml';

window.awbMath = {
  toMathML: text => convertUnicodeMathToMathML(text, { displaystyle: false }),
  toUnicodeMath: mathml => MathMLtoUnicodeMath(mathml),
};
