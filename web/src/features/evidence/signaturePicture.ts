import { directionOf } from './marks';
import { bytesOf, FONT, newPaper } from './pictures';
import { inPixels, pathOf } from './points';
import { INK_WIDTH, SIGNATURE_SIZE, type Stroke } from './strokes';

const INK = '#000000';
/** The largest letters of a typed name, in points of the picture. A long name gets smaller ones. */
const LETTER = 64;
/** The part of the width that a typed name can take. */
const NAME_WIDTH = 0.9;
/** The name of the file tells later that the name was typed and not drawn. */
export const TYPED_SIGNATURE_NAME = 'signature-typed.png';

/** The drawn signature as a picture, black on white whatever the colors of the page are. */
export async function pictureOfSignature(strokes: readonly Stroke[]): Promise<File> {
  const { canvas, paper } = newPaper(SIGNATURE_SIZE);
  paper.strokeStyle = INK;
  paper.lineWidth = INK_WIDTH;
  paper.stroke(new Path2D(pathOf(strokes.map((stroke) => stroke.map((point) => inPixels(point, SIGNATURE_SIZE))))));
  const file = await bytesOf(canvas, 'image/png');
  return new File([file], 'signature.png', { type: file.type });
}

/** The typed name as a picture, in plain type. It does not look like handwriting, because nobody drew it. */
export async function pictureOfName(name: string): Promise<File> {
  const { canvas, paper } = newPaper(SIGNATURE_SIZE);
  const { width, height } = SIGNATURE_SIZE;
  paper.fillStyle = INK;
  paper.textAlign = 'center';
  paper.textBaseline = 'middle';
  paper.direction = directionOf(name);
  paper.font = `${LETTER}px ${FONT}`;
  const letter = LETTER * Math.min(1, (width * NAME_WIDTH) / paper.measureText(name).width);
  paper.font = `${letter}px ${FONT}`;
  paper.fillText(name, width / 2, height / 2);
  const file = await bytesOf(canvas, 'image/png');
  return new File([file], TYPED_SIGNATURE_NAME, { type: file.type });
}
