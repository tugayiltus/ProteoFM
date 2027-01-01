import { expect, test } from '@playwright/test';
import { BOOSTER, itemOf } from '../test/assets';
import { STEPS } from '../test/files';
import { NO_FIGURES } from '../test/overview';
import { administrator, NORTH, SOUTH, WHOLE_ORGANIZATION } from '../test/people';
import { open, server } from './app';

const LIFT = { ...itemOf(BOOSTER), id: '0199b3a0-0000-7000-8000-0000000000d1', code: 'L-1', name: 'Bed lift' };

test('an answer of the earlier organization never shows after a switch', async ({ page }) => {
  // The person has a language, so that the page does not change to the language of the other organization.
  const known = administrator({ organizations: [NORTH, SOUTH], permissions: WHOLE_ORGANIZATION });
  const person = { ...known, user: { ...known.user, locale: 'en' } };
  let current = NORTH;
  let release: () => void = () => undefined;
  const gate = new Promise<void>((resolve) => {
    release = resolve;
  });
  let late = 0;
  const south = `/orgs/${SOUTH.id}`;
  const api = server().on({
    'GET /me': () => ({ ...person, organization: current }),
    'POST /auth/organization': () => {
      current = SOUTH;
      return undefined;
    },
    [`GET ${south}/settings/setup-steps`]: () => STEPS,
    [`GET ${south}/settings/setup-tour`]: () => ({ isOpen: false, steps: [] }),
    [`GET ${south}/assets`]: () => ({ items: [LIFT], total: 1 }),
    [`GET ${south}/asset-categories`]: () => ({ items: [], total: 0 }),
    [`GET ${south}/locations/tree`]: () => [],
    [`GET ${south}/work-orders/summary`]: () => NO_FIGURES,
    [`GET ${south}/work-orders`]: () => ({ items: [], total: 0 }),
  });
  const answer = api.handle;
  api.handle = async (input, init) => {
    if (new URL(new Request(input, init).url).pathname.endsWith(`/orgs/${NORTH.id}/assets`)) {
      await gate;
      late += 1;
    }

    return answer(input, init);
  };
  await open(page, '/menu', api);

  const main = page.getByRole('main');
  await main.getByRole('link', { name: 'Assets', exact: true }).click();
  await expect(page).toHaveURL('/assets');
  await page.getByRole('navigation').getByRole('link', { name: 'Menu', exact: true }).click();
  await main.getByRole('link', { name: 'Organizations' }).click();
  await page.getByRole('button', { name: /South Clinic/ }).click();
  await expect(page).toHaveURL('/');
  await page.getByRole('navigation').getByRole('link', { name: 'Menu', exact: true }).click();
  await main.getByRole('link', { name: 'Assets', exact: true }).click();
  await expect(page.getByText('Bed lift')).toBeVisible();

  release();
  await expect.poll(() => late).toBe(1);
  await expect(page.getByText('Bed lift')).toBeVisible();
  await expect(page.getByText(BOOSTER.name)).toHaveCount(0);
});
