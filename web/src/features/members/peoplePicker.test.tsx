// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { expect, test } from 'vitest';
import { startI18n } from '../../i18n';
import { PeopleChoice } from './PeoplePicker';
import { PEOPLE_PAGE_SIZE } from './members';

test('the pages of the people say whose they are, so that they differ from those of the list beside them', async () => {
  const i18n = await startI18n('en');
  render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={new QueryClient()}>
        <PeopleChoice
          label="Responsible"
          chosen={[]}
          onChange={() => undefined}
          question={{ search: '', page: 1 }}
          onAsk={() => undefined}
          found={{ items: [{ id: 'one', name: 'Ada', isActive: true }], total: PEOPLE_PAGE_SIZE + 1 }}
          error={null}
        />
      </QueryClientProvider>
    </I18nextProvider>,
  );

  expect(screen.getByRole('navigation', { name: 'Pages: Responsible' })).toBeDefined();
});
