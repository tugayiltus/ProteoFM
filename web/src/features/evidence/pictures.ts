import { COLORS, directionOf, letterOf, linesOf, strokeOf, writingOf, type Mark } from './marks';
import { pathOf, type Size } from './points';

export interface OpenedPhoto extends Size {
  /** The photo as an address for `<img>`. The gateway allows `data:`, but no `blob:` for pictures. */
  address: string;
  picture: HTMLImageElement;
}

/** The most that the server takes for a file. */
const MOST_BYTES = 20 * 1024 * 1024;
/** Phones do not draw on a larger canvas. */
const LONGEST_SIDE = 4096;
const QUALITIES = [0.92, 0.8, 0.6];
const PAPER = '#ffffff';
export const FONT = 'sans-serif';
export const FONT_WEIGHT = 700;
/** The edge lies on both sides of a stroke. */
export const EDGE = 2;

const addressOf = (file: Blob) => new Promise<string>((resolve, reject) => {
  const reader = new FileReader();
  reader.onload = () => resolve(reader.result as string);
  reader.onerror = () => reject(reader.error ?? new Error('The photo cannot be read.'));
  reader.readAsDataURL(file);
});

/** Reads a photo in the memory of the page. The browser turns it upright, also in the measures that it gives. */
export async function openPhoto(photo: Blob): Promise<OpenedPhoto> {
  const address = await addressOf(photo);
  const picture = new Image();
  picture.src = address;
  await picture.decode();
  return { address, picture, width: picture.naturalWidth, height: picture.naturalHeight };
}

/** An empty white sheet. */
export function newPaper({ width, height }: Size) {
  const canvas = Object.assign(document.createElement('canvas'), { width, height });
  const paper = canvas.getContext('2d');
  if (!paper) {
    throw new Error('This browser gives no canvas to draw on.');
  }

  paper.fillStyle = PAPER;
  paper.fillRect(0, 0, width, height);
  paper.lineCap = 'round';
  paper.lineJoin = 'round';
  return { canvas, paper };
}

export const bytesOf = (canvas: HTMLCanvasElement, type: string, quality?: number) => new Promise<Blob>((resolve, reject) => {
  canvas.toBlob((file) => (file ? resolve(file) : reject(new Error('The browser made no picture.'))), type, quality);
});

function drawMark(paper: CanvasRenderingContext2D, mark: Mark, size: Size) {
  const { fill, edge } = COLORS[mark.color];
  const stroke = strokeOf(size);
  if (mark.kind !== 'text') {
    const path = new Path2D(pathOf(linesOf(mark, size)));
    for (const [color, width] of [[edge, stroke * EDGE], [fill, stroke]] as const) {
      paper.strokeStyle = color;
      paper.lineWidth = width;
      paper.stroke(path);
    }

    return;
  }

  paper.font = `${FONT_WEIGHT} ${letterOf(size)}px ${FONT}`;
  paper.textAlign = 'center';
  paper.direction = directionOf(mark.words);
  paper.strokeStyle = edge;
  paper.lineWidth = stroke;
  paper.fillStyle = fill;
  for (const { row, x, y } of writingOf(mark, size)) {
    paper.strokeText(row, x, y);
    paper.fillText(row, x, y);
  }
}

/**
 * A new picture with the marks drawn in. The photo itself is only read. The new file is drawn again from its points,
 * so the place, the time and the camera of the photo are not in it.
 */
export async function pictureWithMarks(photo: Blob, marks: readonly Mark[], name: string): Promise<File> {
  const opened = await openPhoto(photo);
  const scale = Math.min(1, LONGEST_SIDE / Math.max(opened.width, opened.height));
  const size = { width: Math.round(opened.width * scale), height: Math.round(opened.height * scale) };
  const { canvas, paper } = newPaper(size);
  paper.drawImage(opened.picture, 0, 0, size.width, size.height);
  marks.forEach((mark) => drawMark(paper, mark, size));
  for (const quality of QUALITIES) {
    const file = await bytesOf(canvas, 'image/jpeg', quality);
    if (file.size <= MOST_BYTES) {
      return new File([file], `${name.replace(/\.[^.]*$/, '')}-marked.jpg`, { type: file.type });
    }
  }

  throw new Error('The picture with the marks is too large.');
}
