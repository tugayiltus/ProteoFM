import { bytesOf, newPaper } from './pictures';
import { inPixels, pathOf } from './points';
import { INK_WIDTH, SIGNATURE_SIZE, type Stroke } from './strokes';

const INK = '#000000';

/** The drawn signature as a picture, black on white whatever the colors of the page are. */
export async function pictureOfSignature(strokes: readonly Stroke[]): Promise<File> {
  const { canvas, paper } = newPaper(SIGNATURE_SIZE);
  paper.strokeStyle = INK;
  paper.lineWidth = INK_WIDTH;
  paper.stroke(new Path2D(pathOf(strokes.map((stroke) => stroke.map((point) => inPixels(point, SIGNATURE_SIZE))))));
  const file = await bytesOf(canvas, 'image/png');
  return new File([file], 'signature.png', { type: file.type });
}
