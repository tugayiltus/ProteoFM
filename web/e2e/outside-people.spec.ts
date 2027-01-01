import { expect, test, type Page } from '@playwright/test';
import { ALL_CONNECTIONS, CONNECTIONS, MATCHED, MATCHES, PERSONNEL_LINK } from '../test/integrations';
import { BORA } from '../test/members';
import { AWAY_IN_SHIFT, CONFLICTS, THERE_IN_LEAVE } from '../test/workforce';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const DESKTOP = { width: 1280, height: 800 };
const SCREENS = [['a phone', NARROW_SCREEN], ['a wide screen', DESKTOP]] as const;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

for (const [size, screen] of SCREENS) {
  test(`on ${size} a person is matched, and a contradiction is decided`, async ({ page }) => {
    await page.setViewportSize(screen);
    const add = `POST ${MATCHES}`;
    const decide = `POST ${CONFLICTS}/${THERE_IN_LEAVE.id}/decide`;
    let matches = [MATCHED];
    let conflicts = [THERE_IN_LEAVE, AWAY_IN_SHIFT];
    const api = server().on({
      [`GET ${CONNECTIONS}`]: () => ({ items: [...ALL_CONNECTIONS, PERSONNEL_LINK], total: ALL_CONNECTIONS.length + 1 }),
      [`GET ${MATCHES}`]: () => ({ items: matches, total: matches.length }),
      [add]: () => {
        const added = { ...MATCHED, id: '0199b3a0-0000-7000-8000-00000000f502', outsideId: 'P-2001' };
        matches = [MATCHED, added];
        return added;
      },
      [`GET ${CONFLICTS}`]: () => ({ items: conflicts, total: conflicts.length }),
      [decide]: () => {
        conflicts = [AWAY_IN_SHIFT];
        return { ...THERE_IN_LEAVE, review: 'Accepted', version: THERE_IN_LEAVE.version + 1 };
      },
    });
    await open(page, '/integrations/people', api);
    await expect(page.getByText(MATCHED.outsideId, { exact: true })).toBeVisible();
    await expectUsable(page);
    await press(page, page.getByRole('button', { name: 'Match a person' }));
    const dialog = page.getByRole('dialog', { name: 'Match a person' });
    await press(page, dialog.getByRole('combobox', { name: /^System/ }));
    await page.getByRole('option', { name: PERSONNEL_LINK.sourceSystem }).click();
    await dialog.getByRole('textbox', { name: /^Number there/ }).fill('P-2001');
    await press(page, dialog.getByRole('button', { name: `Choose ${BORA.displayName}` }));
    await expectUsable(page);
    await press(page, dialog.getByRole('button', { name: 'Save' }));
    await expect(dialog).toBeHidden();
    await expect(page.getByText('P-2001', { exact: true })).toBeVisible();
    await expectUsable(page);
    expect(api.sent(add)).toEqual([{ sourceSystem: PERSONNEL_LINK.sourceSystem, outsideId: 'P-2001', membershipId: BORA.id }]);

    await open(page, '/outside-people/conflicts', api);
    const accept = page.getByRole('button', { name: new RegExp(`^Accept for ${THERE_IN_LEAVE.name}: There from`) });
    await expect(accept).toBeVisible();
    await expect(page.getByText(/^Away from Jan 22, 2027/)).toBeVisible();
    await expectUsable(page);
    await press(page, accept);
    await expect(page.getByText(`The entry about ${THERE_IN_LEAVE.name} counts from now on.`, { exact: true })).toBeVisible();
    await expect(accept).toHaveCount(0);
    await expect(page.getByRole('heading', { level: 1, name: 'Contradictions from outside systems' })).toBeFocused();
    await expectUsable(page);
    expect(api.sent(decide)).toEqual([{ version: THERE_IN_LEAVE.version, isAccepted: true }]);
  });
}
