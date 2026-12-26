/** A place in a picture: 0 is its left or upper edge, 1 the right or lower one. */
export interface Point {
  x: number;
  y: number;
}

export interface Size {
  width: number;
  height: number;
}

export const between = (value: number, least: number, most: number) => Math.min(Math.max(value, least), most);

/** The place under a finger, pen or mouse. Outside of the frame it is the nearest place on the edge. */
export const placeIn = (frame: Pick<DOMRect, 'left' | 'top' | 'width' | 'height'>, at: { clientX: number; clientY: number }): Point => ({
  x: between((at.clientX - frame.left) / frame.width, 0, 1),
  y: between((at.clientY - frame.top) / frame.height, 0, 1),
});

export const inPixels = ({ x, y }: Point, { width, height }: Size): Point => ({ x: x * width, y: y * height });

const DECIMALS = 2;

/** Lines as the text that both SVG and a canvas understand. A line of one point becomes a dot. */
export const pathOf = (lines: readonly (readonly Point[])[]) => lines
  .map((line) => (line.length === 1 ? [...line, ...line] : line)
    .map(({ x, y }, index) => `${index === 0 ? 'M' : 'L'}${x.toFixed(DECIMALS)} ${y.toFixed(DECIMALS)}`).join(' '))
  .join(' ');
