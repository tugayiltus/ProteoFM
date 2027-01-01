// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, NORTH, SOUTH } from '../../../test/people';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { OFFERED, personOf, PORTAL, portalLine, PUMP_CARE, SUBMITTED } from '../../../test/vendors';

const ONE = `${PORTAL}/${OFFERED.id}`;
const PAGE = `/vendor/jobs/${OFFERED.id}`;
const STEP = `POST ${ONE}/updates`;
const ACCEPTED = { ...OFFERED, status: 'Accepted' as const, version: 2 };

/** The fake server throws on every other request, so a page that asks for something from inside fails its test. */
const portal = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': personOf(PUMP_CARE),
  [`GET ${PORTAL}`]: () => ({ items: [portalLine(OFFERED)], total: 1 }),
  [`GET ${ONE}`]: () => OFFERED,
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));

test.each(['/', '/work-orders', '/vendors', '/menu', '/no-such-page'])('%s leads a person of a vendor to the own jobs', async (path) => {
  const app = await openApp(path, portal());

  expect(await screen.findByRole('heading', { level: 1, name: 'Your jobs' })).toBeVisible();
  expect(app.address()).toBe('/vendor/jobs');
  expect(await screen.findByRole('link', { name: OFFERED.title })).toHaveAttribute('href', PAGE);
});

test('the frame leads only to the own account', async () => {
  await openApp('/vendor/jobs', portal());

  await screen.findByRole('link', { name: OFFERED.title });
  const addresses = screen.getAllByRole('link').map((link) => link.getAttribute('href')).filter((href) => !href?.startsWith('#'));
  expect(new Set(addresses)).toEqual(new Set(['/vendor/jobs', '/vendor/orders', '/profile', '/profile/security', '/profile/data', PAGE]));
  const pages = within(screen.getByRole('navigation', { name: 'Main navigation' }));
  expect(pages.getByRole('link', { name: 'Your jobs' })).toHaveAttribute('aria-current', 'page');
  expect(pages.getByRole('link', { name: 'Profile' })).not.toHaveAttribute('aria-current');
});

test.each([
  ['/profile', 'Personal details'],
  ['/profile/data', 'Your requests'],
])('%s asks nothing that is only for members, so it shows no refusal', async (path, part) => {
  const preferences = `GET /orgs/${NORTH.id}/user-preferences`;
  const settings = `GET /orgs/${NORTH.id}/settings`;
  const server = portal({
    'GET /profile': { displayName: 'Nora Vale', email: 'nora@pump.test', locale: null, timeZone: null, version: 1 },
    'GET /profile/security': { hasPassword: true, mfaEnabled: false, recoveryCodesLeft: 0 },
    'GET /profile/data-requests': { items: [], total: 0 },
    [preferences]: problem(403, 'auth.forbidden'),
    [settings]: problem(403, 'auth.forbidden'),
  });
  await openApp(path, server);

  await screen.findByRole('heading', { name: part });
  expect(server.calls.map(({ route }) => route)).not.toEqual(expect.arrayContaining([preferences]));
  expect(server.calls.map(({ route }) => route)).not.toEqual(expect.arrayContaining([settings]));
  expect(screen.queryByText('You are not allowed to do this.')).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Date view' })).not.toBeInTheDocument();
});

test('whoever belongs to two organizations can go to the other one', async () => {
  const app = await openApp('/vendor/jobs', portal({ 'GET /me': { ...personOf(PUMP_CARE), organizations: [NORTH, SOUTH] } }));
  await app.user.click(await screen.findByRole('link', { name: 'Organizations' }));

  expect(await screen.findByRole('button', { name: new RegExp(SOUTH.name) })).toBeVisible();
});

test('a job shows its instructions and only the files that were shared, and nothing about a rating', async () => {
  await openApp(PAGE, portal());

  expect(await screen.findByText(OFFERED.instructions)).toBeVisible();
  expect(screen.getByRole('link', { name: 'plan.pdf' })).toHaveAttribute('href', expect.stringContaining(`/vendor-portal/jobs/${OFFERED.id}/files/`));
  expect(screen.queryByText(SUBMITTED.internalNote ?? '')).toBeNull();
  expect(screen.queryByText(/rating|rate/i)).toBeNull();
});

test('a job is accepted with one press, and then the next steps are there', async () => {
  let job: typeof OFFERED = OFFERED;
  const server = portal({
    [`GET ${ONE}`]: () => job,
    [STEP]: () => {
      job = ACCEPTED;
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  expect(screen.queryByRole('button', { name: 'Hand in for review' })).toBeNull();
  await press(app, 'Accept the job');

  expect(await screen.findByRole('button', { name: 'Hand in for review' })).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Accept the job' })).toBeNull();
  expect(server.sent(STEP)).toEqual([{ step: 'Accept', text: null, plannedArrivalAt: null, version: 1 }]);
});

test('a job goes back only with a reason, and then the list is there', async () => {
  let items = [portalLine(OFFERED)];
  const server = portal({
    [`GET ${PORTAL}`]: () => ({ items, total: items.length }),
    [STEP]: () => {
      items = [];
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  await press(app, 'Give the job back');
  const dialog = await dialogOf('Give the job back');
  await app.user.click(dialog.getByRole('button', { name: 'Give the job back' }));
  expect(server.sent(STEP)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'No pump of this size');
  await app.user.click(dialog.getByRole('button', { name: 'Give the job back' }));

  expect(await screen.findByText('No open jobs')).toBeVisible();
  expect(server.sent(STEP)).toEqual([{ step: 'Decline', text: 'No pump of this size', plannedArrivalAt: null, version: 1 }]);
  expect(app.address()).toBe('/vendor/jobs');
});

test('the arrival is planned as a time at the organization', async () => {
  const server = portal({ [`GET ${ONE}`]: () => ACCEPTED, [STEP]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Plan the arrival');
  const dialog = await dialogOf('Plan the arrival');
  await app.user.type(dialog.getByRole('combobox', { name: /^Planned arrival/ }), '2027-01-05{Enter}');
  const time = dialog.getByRole('textbox', { name: /^Planned arrival/ });
  await app.user.clear(time);
  await app.user.type(time, '10:15 AM');
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Plan the arrival' }));

  await waitFor(() => expect(server.sent(STEP)).toHaveLength(1));
  const [sent] = server.sent(STEP) as [{ step: string; plannedArrivalAt: string }];
  expect(sent.step).toBe('PlanArrival');
  expect(Date.parse(sent.plannedArrivalAt)).toBe(Date.parse('2027-01-05T07:15:00Z'));
});

test('a text that is no day never sends the arrival before it', async () => {
  const server = portal({ [`GET ${ONE}`]: () => ACCEPTED });
  const app = await openApp(PAGE, server);
  await press(app, 'Plan the arrival');
  const dialog = await dialogOf('Plan the arrival');
  const day = dialog.getByRole<HTMLInputElement>('combobox', { name: /^Planned arrival/ });
  await app.user.type(day, '2027-01-05{Enter}');
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Plan the arrival' }));

  expect(await dialog.findByText('Check this value.')).toBeInTheDocument();
  expect(server.sent(STEP)).toEqual([]);
});

test('a text that is no time never sends the arrival before it', async () => {
  const server = portal({ [`GET ${ONE}`]: () => ACCEPTED });
  const app = await openApp(PAGE, server);
  await press(app, 'Plan the arrival');
  const dialog = await dialogOf('Plan the arrival');
  await app.user.type(dialog.getByRole('combobox', { name: /^Planned arrival/ }), '2027-01-05{Enter}');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Planned arrival/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Plan the arrival' }));

  await expectUnreadRefused();
  expect(server.sent(STEP)).toEqual([]);
});

test.each([
  ['Report progress', 'ReportProgress'], ['Hand in for review', 'Submit'],
])('%s sends its text with the version that the person saw', async (name, step) => {
  const server = portal({ [`GET ${ONE}`]: () => ACCEPTED, [STEP]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, name);
  const dialog = await dialogOf(name);
  await app.user.type(dialog.getByRole('textbox', { name: /^Message/ }), 'The seal is new');
  await app.user.click(dialog.getByRole('button', { name }));

  await waitFor(() => expect(server.sent(STEP)).toEqual([{ step, text: 'The seal is new', plannedArrivalAt: null, version: 2 }]));
});

test('proof goes to the job, and is no link before it was checked', async () => {
  const upload = `POST ${ONE}/files`;
  let job: typeof OFFERED = ACCEPTED;
  const server = portal({
    [`GET ${ONE}`]: () => job,
    [upload]: () => {
      const [shared] = OFFERED.files;
      job = { ...ACCEPTED, files: shared ? [{ ...shared, name: 'seal.png', isOwn: true, scanState: 'Waiting' }] : [] };
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  await screen.findByRole('button', { name: 'Report progress' });
  await app.user.upload(screen.getByLabelText(/^Add a photo or a document/, { selector: 'input[type=file]' }), chosenFile('seal.png', 'image/png'));
  await press(app, 'Upload');

  expect(await screen.findByText('seal.png')).toBeVisible();
  expect(server.asked(upload)).toEqual(['name=seal.png']);
  expect(screen.queryByRole('link', { name: 'seal.png' })).toBeNull();
});

test('while the organization checks the work there is nothing to press', async () => {
  await openApp(PAGE, portal({ [`GET ${ONE}`]: () => ({ ...OFFERED, status: 'Submitted', submittedAt: '2027-01-04T13:00:00Z' }) }));

  expect(await screen.findByText(/The organization now checks your work/)).toBeVisible();
  expect(screen.queryByRole('button', { name: /Accept|Report|Hand in|Give the job back/ })).toBeNull();
});

test('work that came back shows the reason', async () => {
  await openApp(PAGE, portal({ [`GET ${ONE}`]: () => ({ ...ACCEPTED, status: 'InProgress', returnReason: 'It still leaks' }) }));

  expect(await screen.findByText('It still leaks')).toBeVisible();
  expect(screen.getByText('Sent back to you')).toBeVisible();
});

test('a job that is cancelled while its page is open leaves nothing on the screen', async () => {
  let isCancelled = false;
  const server = portal({
    [`GET ${ONE}`]: () => (isCancelled ? problem(404, 'not_found') : ACCEPTED),
    [STEP]: () => problem(404, 'not_found'),
  });
  const app = await openApp(PAGE, server);
  await press(app, 'Report progress');
  const dialog = await dialogOf('Report progress');
  await app.user.type(dialog.getByRole('textbox', { name: /^Message/ }), 'Half done');
  isCancelled = true;
  await app.user.click(dialog.getByRole('button', { name: 'Report progress' }));

  expect(await screen.findByText('This job is no longer open to you')).toBeVisible();
  expect(screen.queryByRole('dialog')).toBeNull();
  for (const text of [OFFERED.title, OFFERED.instructions, OFFERED.number, 'plan.pdf']) {
    expect(screen.queryByText(text)).toBeNull();
  }
});

test('an access that has ended is said plainly, without a job', async () => {
  await openApp('/vendor/jobs', portal({ [`GET ${PORTAL}`]: () => problem(403, 'auth.forbidden') }));

  expect(await screen.findByText('Your access has ended')).toBeVisible();
  expect(screen.queryByText(OFFERED.title)).toBeNull();
});

test('somebody from inside gets no jobs of vendors at that address', async () => {
  await openApp('/vendor/jobs', portal({ 'GET /me': account(), [`GET ${PORTAL}`]: () => problem(403, 'auth.forbidden') }));

  expect(await screen.findByText('Your access has ended')).toBeVisible();
});
