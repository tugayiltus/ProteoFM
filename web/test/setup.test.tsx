// @vitest-environment jsdom
import { useAnnounce } from '@astryxdesign/core/hooks';
import { render, screen } from '@testing-library/react';
import { useEffect } from 'react';
import { expect, test } from 'vitest';

const WORDS = 'Words of the test before';

function Speaker() {
  const announce = useAnnounce();
  useEffect(() => { announce(WORDS); }, [announce]);
  return null;
}

// The two tests belong together: the first ends before its words are written, the second must not find them.
test('a test can end while an announcement still waits for its frame', () => {
  render(<Speaker />);
  expect(document.querySelector('[data-astryx-live-region="polite"]')).toBeInTheDocument();
  expect(screen.queryByText(WORDS)).not.toBeInTheDocument();
});

test('the announcement of the test before does not appear in the next one', async () => {
  await new Promise((resolve) => { window.requestAnimationFrame(resolve); });
  expect(screen.queryByText(WORDS)).not.toBeInTheDocument();
});
