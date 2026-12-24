import { screen, waitFor } from '@testing-library/react';
import { expect } from 'vitest';

/** What a screen reader is told at once. Astryx keeps an empty region of its own for this on every page. */
export const alertText = () => screen.queryAllByRole('alert').map((element) => element.textContent).join(' ').trim();

export const expectAlert = (text: string) => waitFor(() => expect(alertText()).toContain(text));
