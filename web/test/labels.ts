import type { components } from '../src/api/schema';

type LabelItem = components['schemas']['LabelItem'];

export const LABEL_CODE = 'K7M2P9XQ4T';
export const REVOKED_CODE = 'H3J4K5M6N7';
export const LABEL: LabelItem = { id: '0199b3a0-0000-7000-8000-0000000000e1', code: LABEL_CODE, createdAt: '2026-12-01T08:00:00Z', revokedAt: null };
export const NEXT_LABEL: LabelItem = { ...LABEL, id: '0199b3a0-0000-7000-8000-0000000000e2', code: 'B4C5D6E7F8' };

/** The answer of the server with the drawing of a label. */
export const drawing = () => new Response(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 246"><rect width="200" height="246" fill="#ffffff"/></svg>',
  { headers: { 'Content-Type': 'image/svg+xml' } },
);
