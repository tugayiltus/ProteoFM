// @vitest-environment jsdom
import { render, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { screenWith } from '../../test/screens';
import { DetailColumns } from './DetailColumns';
import { SettingsGroup } from './SettingsGroup';

const headings = () => screen.getAllByRole('heading').map(({ textContent }) => textContent);

const show = () => render(
  <DetailColumns facts={<SettingsGroup title="Facts">Facts</SettingsGroup>} rest={<SettingsGroup title="Rest">Rest</SettingsGroup>}>
    <SettingsGroup title="Content">Content</SettingsGroup>
  </DetailColumns>,
);

test('on a narrow screen the facts come first and the rest comes last', () => {
  show();
  expect(headings()).toEqual(['Facts', 'Content', 'Rest']);
});

test('on a wide screen the content comes first and the facts stand beside it', () => {
  screenWith('(min-width: 64rem)');
  show();
  expect(headings()).toEqual(['Content', 'Facts', 'Rest']);
});
