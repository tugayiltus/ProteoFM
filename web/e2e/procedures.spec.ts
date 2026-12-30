import { expect, test } from '@playwright/test';
import { CLIP, PHOTO } from '../test/files';
import { NORTH } from '../test/people';
import { FORM, NEW_ROUND, PROCEDURES, procedureServer, PUMP_ROUND } from '../test/procedures';
import { READ } from '../test/translations';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, picture, server } from './app';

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
  await expect(page.getByRole('button', { name: 'Publish' })).toHaveAttribute('aria-disabled', 'true');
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
  await page.setViewportSize(NARROW_SCREEN);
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
  // Asking for translations only reads.
  const writes = api.calls.map(({ route }) => route).filter((route) => !route.startsWith('GET') && route !== READ);
  expect(new Set(writes)).toEqual(new Set([`POST ${PROCEDURES}/${PUMP_ROUND.id}/versions/2/preview`]));
});

test('files and contents of a step are added and shown on a phone', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const [checks, ...others] = FORM.sections;
  if (!checks) {
    throw new Error('The form of the tests has a first section');
  }

  const seal = { type: 'picture', id: 'c0000000-0000-7000-8000-000000000001', phase: 'Work', label: 'The seal from below', fileId: PHOTO.id } as const;
  const library = procedureServer({ files: [PHOTO], definition: { sections: [{ ...checks, fields: [...checks.fields, seal] }, ...others] } });
  const api = server().on({
    ...library.routes,
    [`POST ${PROCEDURES}/${PUMP_ROUND.id}/files`]: () => {
      library.state.files = [CLIP, PHOTO];
      return CLIP;
    },
    [`GET /orgs/${NORTH.id}/files/${PHOTO.id}/content`]: picture,
    [`GET /orgs/${NORTH.id}/files/${CLIP.id}/content`]: () => new Response('moving images', { headers: { 'Content-Type': 'video/mp4' } }),
  });
  await open(page, `/procedures/${PUMP_ROUND.id}/edit`, api);

  await page.locator('input[type=file]').setInputFiles({ name: 'bleeding.mp4', mimeType: 'video/mp4', buffer: Buffer.from('moving images') });
  await page.getByRole('button', { name: 'Upload' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('The file is saved.')).toBeVisible();
  await expect(page.getByRole('list', { name: 'Files of the procedure' }).getByRole('link', { name: 'bleeding.mp4' })).toBeVisible();

  await page.getByRole('list', { name: 'Fields of the section' }).getByRole('button', { name: /^Pressure/ }).click();
  await page.getByRole('textbox', { name: /^Note/ }).fill('Close the valve first.');
  await page.getByRole('textbox', { name: /^Web address/ }).fill('https://north.test/größe');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('textbox', { name: /^Web address/ })).toHaveValue('https://north.test/gr%C3%B6%C3%9Fe');
  await page.getByRole('combobox', { name: /^Video/ }).click();
  await page.getByRole('option', { name: 'bleeding.mp4' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('The draft is saved.')).toBeVisible();

  await page.goto(`/procedures/${PUMP_ROUND.id}/preview`);
  await expect(page.getByRole('img', { name: 'The seal from below' })).toBeVisible();
  await expect(page.getByText('Close the valve first.')).toBeVisible();
  await expect(page.getByRole('link', { name: /north\.test/ })).toHaveAttribute('href', 'https://north.test/gr%C3%B6%C3%9Fe');
  await page.getByRole('button', { name: /^Load the video bleeding\.mp4/ }).focus();
  await page.keyboard.press('Enter');
  const player = page.locator('video');
  await expect(player).toHaveAttribute('src', /^blob:/);
  await expect(player).toBeFocused();
  expect(await player.evaluate((video: HTMLVideoElement) => video.controls && !video.autoplay && video.paused)).toBe(true);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
