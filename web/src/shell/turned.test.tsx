// @vitest-environment jsdom
import { render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { startI18n } from '../i18n';
import { Turned } from './Turned';

test('the result names the record and its new state, and only after an answer', async () => {
  await startI18n('en');
  const { rerender } = render(<Turned by={{ isSuccess: false, variables: { name: 'Night', isActive: true } }} />);
  expect(screen.queryByRole('status')).toBeNull();
  rerender(<Turned by={{ isSuccess: true, variables: { name: 'Night', isActive: true } }} />);
  expect(screen.getByRole('status')).toHaveTextContent('Deactivated: Night');
  rerender(<Turned by={{ isSuccess: true, variables: { name: 'Night', isActive: false } }} />);
  expect(screen.getByRole('status')).toHaveTextContent('Activated: Night');
});
