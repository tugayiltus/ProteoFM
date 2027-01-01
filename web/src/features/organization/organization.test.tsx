// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem } from '../../../test/fakeApi';
import { chosenFile, PHOTO, SETTINGS, STEPS } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH } from '../../../test/people';
import { typeOverAndLeave } from '../../../test/queries';

const ROOT = `/orgs/${NORTH.id}/settings`;
const PAGE = '/admin/organization';
const LOGO = { ...SETTINGS, logoId: PHOTO.id, logoState: 'Clean' as const, version: 4 };

const server = (more: ConstructorParameters<typeof FakeApi>[0] = {}) => new FakeApi({
  'GET /me': () => administrator(),
  [`GET ${ROOT}`]: () => SETTINGS,
  [`GET ${ROOT}/setup-steps`]: () => STEPS,
  ...more,
});

test('the settings are saved with the version that was read, and the frame shows the new name', async () => {
  let name = SETTINGS.name;
  const api = server({
    'GET /me': () => administrator({ organization: { ...NORTH, name } }),
    [`GET ${ROOT}`]: () => ({ ...SETTINGS, name, version: name === SETTINGS.name ? SETTINGS.version : SETTINGS.version + 1 }),
    [`PUT ${ROOT}`]: () => {
      name = 'North Hospital';
      return { ...SETTINGS, name, version: SETTINGS.version + 1 };
    },
  });
  const { user } = await openApp(PAGE, api);

  const input = await screen.findByRole('textbox', { name: /^Name/ });
  await user.clear(input);
  await user.type(input, ' North Hospital ');
  await user.click(screen.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Save' })).toHaveFocus());
  expect(api.sent(`PUT ${ROOT}`)).toEqual([{ name: 'North Hospital', defaultLocale: 'en', timeZone: 'Europe/Istanbul', personalDataNote: '', repeatDays: 30, version: 3 }]);
  expect(await screen.findByRole('link', { name: /North Hospital/ })).toBeInTheDocument();
});

test('the days of a repeated fault are kept with the settings, and a number that cannot be read is not saved', async () => {
  const api = server({ [`PUT ${ROOT}`]: () => ({ ...SETTINGS, repeatDays: 14, version: SETTINGS.version + 1 }) });
  const { user } = await openApp(PAGE, api);
  const days = await screen.findByRole<HTMLInputElement>('spinbutton', { name: /^Days in which a fault repeats/ });
  expect(days).toHaveDisplayValue('30');
  // A number above the limit becomes the limit.
  await typeOverAndLeave(user, days, '366');
  expect(days).toHaveDisplayValue('365');
  await typeOverAndLeave(user, days, '1.5');
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(days).toBeInvalid());
  expect(api.sent(`PUT ${ROOT}`)).toEqual([]);
  await typeOverAndLeave(user, days, '14');
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(api.sent(`PUT ${ROOT}`)).toMatchObject([{ repeatDays: 14, version: SETTINGS.version }]));
});

test('a change by somebody else is not overwritten', async () => {
  const { user } = await openApp(PAGE, server({ [`PUT ${ROOT}`]: () => problem(409, 'version.conflict') }));

  await user.click(await screen.findByRole('button', { name: 'Save' }));

  expect(await screen.findByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
});

test('a logo is uploaded, shown in the frame and removed', async () => {
  let current = SETTINGS;
  const remove = `DELETE /orgs/${NORTH.id}/files/${PHOTO.id}`;
  const api = server({
    'GET /me': () => administrator({ logoId: current.logoId }),
    [`GET ${ROOT}`]: () => current,
    [`POST ${ROOT}/logo`]: () => {
      current = LOGO;
      return PHOTO;
    },
    [remove]: () => {
      current = SETTINGS;
      return undefined;
    },
  });
  const { user, container } = await openApp(PAGE, api);
  const logos = () => container.querySelectorAll(`img[src="/api/v1${ROOT}/logo?v=${PHOTO.id}"]`);

  await user.upload(
    await screen.findByLabelText(/^Logo/, { selector: 'input[type=file]' }), chosenFile('logo.png', 'image/png'),
  );
  await user.click(screen.getByRole('button', { name: 'Upload' }));

  await waitFor(() => expect(logos()).toHaveLength(2));
  expect(api.sent(`POST ${ROOT}/logo`)).toEqual([{ type: 'image/png', text: 'pixels' }]);

  await user.click(screen.getByRole('button', { name: 'Remove the logo' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Remove the logo' }));
  await waitFor(() => expect(logos()).toHaveLength(0));
  expect(api.sent(remove)).toHaveLength(1);
});

test('a logo that is being checked is not drawn yet', async () => {
  const { container } = await openApp(PAGE, server({ [`GET ${ROOT}`]: () => ({ ...SETTINGS, logoState: 'Waiting' }) }));
  expect(await screen.findByText(/^Being checked/)).toBeInTheDocument();
  expect(container.querySelector('img[src*="/logo"]')).toBeNull();
});

test('the setup steps lead to their pages and say what is done', async () => {
  const { user } = await openApp(PAGE, server());

  const list = within(await screen.findByRole('list', { name: 'First steps' }));
  const [logo, locations, members] = list.getAllByRole('listitem') as [HTMLElement, HTMLElement, HTMLElement];
  expect(within(logo).getByText('Open')).toBeInTheDocument();
  expect(within(locations).getByText('Done')).toBeInTheDocument();
  expect(within(locations).getByRole('link')).toHaveAttribute('href', '/locations');
  expect(within(members).getByRole('link')).toHaveAttribute('href', '/admin/invitations');
  await user.click(within(logo).getByRole('button'));
  expect(screen.getByRole('heading', { name: 'Logo' })).toHaveFocus();
});
