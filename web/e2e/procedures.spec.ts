import { expect, test } from '@playwright/test';
import { NEW_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../test/procedures';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 360, height: 740 };
const ONE = `${PROCEDURES}/${NEW_ROUND.id}`;

test('a procedure is written, tried out, published and copied', async ({ page }) => {
  const library = procedureServer({
    item: NEW_ROUND,
    definition: { sections: [] },
    check: ({ sections }) => (sections.length === 0 ? [{ kind: 'NoFields' }] : []),
  });
  const api = server().on({
    ...library.routes,
    [`GET ${PROCEDURES}`]: () => ({ items: [PUMP_ROUND], total: 1 }),
    [`POST ${PROCEDURES}`]: () => Response.json(NEW_ROUND, { status: 201 }),
    [`POST ${ONE}/copy`]: () => Response.json(PUMP_ROUND, { status: 201 }),
  });
  await open(page, '/procedures', api);

  await page.getByRole('button', { name: 'New procedure' }).click();
  const details = page.getByRole('dialog', { name: 'New procedure' });
  await details.getByRole('textbox', { name: /^Title/ }).fill('Pump round');
  await details.getByRole('textbox', { name: /^Code/ }).fill('PMP-2');
  await expectAccessible(page);
  await details.getByRole('button', { name: 'Save' }).click();

  await expect(page).toHaveURL(`/procedures/${NEW_ROUND.id}/edit`);
  await expect(page.getByText('The form has no fields.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Publish' })).toBeDisabled();
  await page.getByRole('button', { name: 'Add section' }).click();
  await page.getByRole('textbox', { name: /^Title of the section/ }).fill('Checks');
  for (const label of ['Second question', 'First question']) {
    await page.getByRole('button', { name: 'Add field' }).click();
    await page.getByRole('textbox', { name: /^Question or label/ }).fill(label);
  }

  await page.getByRole('button', { name: /^Reorder First question/ }).focus();
  await page.keyboard.press('Space');
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('list', { name: 'Fields of the section' }).getByRole('listitem').first()).toContainText('First question');
  await expectAccessible(page);
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('The draft is saved.')).toBeVisible();
  expect(library.state.definition.sections[0]?.fields.map(({ label }) => label)).toEqual(['First question', 'Second question']);

  await page.getByRole('button', { name: 'Publish' }).click();
  const question = page.getByRole('alertdialog', { name: 'Publish Pump round?' });
  await expect(question).toContainText('can no longer be changed');
  await expectAccessible(page);
  await question.getByRole('button', { name: 'Publish' }).click();
  await expect(page).toHaveURL(`/procedures/${NEW_ROUND.id}`);
  await expect(page.getByRole('link', { name: 'Version 1', exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Copy version 1' }).click();
  const copy = page.getByRole('dialog', { name: 'Copy Pump round' });
  await copy.getByRole('textbox', { name: /^Code/ }).fill('PMP-1');
  await expectAccessible(page);
  await copy.getByRole('button', { name: 'Copy' }).click();
  await expect(page).toHaveURL(`/procedures/${PUMP_ROUND.id}`);
  expect(api.sent(`POST ${ONE}/copy`)).toEqual([{ code: 'PMP-1', title: 'Pump round (copy)', number: 1 }]);
});

test('on a phone the form is filled in, and nothing but the preview is sent', async ({ page }) => {
  await page.setViewportSize(PHONE);
  const api = server();
  await open(page, `/procedures/${PUMP_ROUND.id}/preview?version=2`, api);
  await expect(page.getByRole('textbox', { name: /Where does it leak/ })).toHaveCount(0);
  await page.getByRole('radio', { name: 'Yes' }).check();
  await page.getByRole('textbox', { name: /Where does it leak/ }).fill('At the seal');
  await page.getByRole('spinbutton', { name: /Pressure/ }).fill('9');
  await page.getByRole('button', { name: 'Check answers' }).click();
  await expect(page.getByText('Everything required is answered.')).toBeVisible();
  await expect(page.getByText('Outside the expected range.').first()).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  const writes = api.calls.map(({ route }) => route).filter((route) => !route.startsWith('GET'));
  expect(new Set(writes)).toEqual(new Set([`POST ${PROCEDURES}/${PUMP_ROUND.id}/versions/2/preview`]));
});
