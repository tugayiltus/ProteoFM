import type { PointerEvent } from 'react';
import { COLORS, boxOf, directionOf, letterOf, linesOf, strokeOf, writingOf, type Mark, type MarkPart } from './marks';
import { EDGE, FONT, FONT_WEIGHT } from './pictures';
import { inPixels, pathOf, type Size } from './points';

/** How much wider than the stroke a line can be touched. */
const REACH = 8;
/** The handles at the ends of a chosen line, in widths of the stroke. */
const HANDLE = 2;
const HANDLE_REACH = 5;
const ENDS = ['from', 'to'] as const;

interface Props {
  mark: Mark;
  size: Size;
  isChosen?: boolean;
  /** Without it the mark does not react, so that a new one can be drawn over it. */
  onGrab?: ((part: MarkPart, event: PointerEvent) => void) | undefined;
}

/** One mark over the photo. It has the same shape as in the picture that `pictureWithMarks` makes. */
export function MarkShape({ mark, size, isChosen = false, onGrab }: Props) {
  const { fill, edge } = COLORS[mark.color];
  const stroke = strokeOf(size);
  const touch = { fill: 'none', stroke: 'none', style: { touchAction: 'pinch-zoom', cursor: 'move' } } as const;
  if (mark.kind === 'text') {
    const box = boxOf(mark, size);
    return (
      <g>
        {writingOf(mark, size).map(({ row, x, y }) => (
          <text
            key={y}
            x={x}
            y={y}
            direction={directionOf(mark.words)}
            textAnchor="middle"
            fontFamily={FONT}
            fontSize={letterOf(size)}
            fontWeight={FONT_WEIGHT}
            fill={fill}
            stroke={edge}
            strokeWidth={stroke}
            strokeLinejoin="round"
            paintOrder="stroke"
          >
            {row}
          </text>
        ))}
        {isChosen && (
          <>
            <rect {...box} fill="none" stroke={COLORS.white.edge} strokeWidth={stroke * EDGE} />
            <rect {...box} fill="none" stroke={COLORS.white.fill} strokeWidth={stroke} />
          </>
        )}
        {onGrab && <rect {...box} {...touch} pointerEvents="all" onPointerDown={(event) => onGrab('whole', event)} />}
      </g>
    );
  }

  const path = pathOf(linesOf(mark, size));
  return (
    <g strokeLinecap="round" strokeLinejoin="round">
      <path d={path} fill="none" stroke={edge} strokeWidth={stroke * EDGE} />
      <path d={path} fill="none" stroke={fill} strokeWidth={stroke} />
      {onGrab && <path d={path} {...touch} strokeWidth={stroke * REACH} pointerEvents="stroke" onPointerDown={(event) => onGrab('whole', event)} />}
      {isChosen && ENDS.map((end) => {
        const { x, y } = inPixels(mark[end], size);
        return (
          <g key={end}>
            <circle cx={x} cy={y} r={stroke * HANDLE} fill={COLORS.white.fill} stroke={COLORS.white.edge} strokeWidth={stroke / EDGE} />
            {onGrab && <circle cx={x} cy={y} r={stroke * HANDLE_REACH} {...touch} pointerEvents="all" onPointerDown={(event) => onGrab(end, event)} />}
          </g>
        );
      })}
    </g>
  );
}
