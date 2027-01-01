// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { ATTEMPT, founder, INVITED, OPENED, REGISTRATION_CODE } from '../../../test/onboarding';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';

const MAIL = 'POST /registration';
const PREVIEW = 'POST /registration/preview';
const CONFIRM = 'POST /registration/confirm';
const STATE = 'GET /onboarding';
const OPEN = 'POST /onboarding/organizations';
const JOIN = `POST /onboarding/invitations/${INVITED.id}/accept`;
const END = 'POST /onboarding/end';
const TOUR = `/orgs/${NORTH.id}/settings/setup-tour`;
const CONFIRM_PAGE = `/register/confirm#code=${REGISTRATION_CODE}`;
const NEW_PAGE = `/organizations/new?attempt=${ATTEMPT}`;
const PASSWORD = 'a new long password';
const IS_OPEN = { 'GET /registration': () => ({ isOpen: true }) };

const onboarding = (more: Record<string, Handler | Reply> = {}) => new FakeApi({ ...IS_OPEN, [STATE]: () => founder(), ...more });
const administrator = () => account({ permissions: [{ permission: 'ManageOrgSettings', facilityIds: null }] });

async function fillOrganization(app: Awaited<ReturnType<typeof openApp>>) {
  await app.user.type(await screen.findByRole('textbox', { name: /^Name of the organization/ }), ' West Clinic ');
  const sector = screen.getByRole('combobox', { name: /^Field of work/ });
  await app.user.click(sector);
  await app.user.click(await listOf(sector).findByRole('option', { name: 'Healthcare', hidden: true }));
  await app.user.type(screen.getByRole('textbox', { name: /^First site/ }), 'Main building');
}

test('the sign-in leads to the registration only where the operator allows it', async () => {
  const closed = await openApp('/sign-in', new FakeApi());
  await screen.findByRole('link', { name: 'Forgot your password?' });
  expect(screen.queryByRole('link', { name: 'Open an organization' })).toBeNull();
  closed.unmount();
  await openApp('/sign-in', onboarding());
  expect(await screen.findByRole('link', { name: 'Open an organization' })).toHaveAttribute('href', '/register');
});

test('a closed installation says so and asks for nothing', async () => {
  await openApp('/register', new FakeApi());
  expect(await screen.findByText('New organizations cannot be opened here. Ask the operator of this server.')).toBeInTheDocument();
  expect(screen.queryByRole('textbox')).toBeNull();
});

test('the answer to an address does not tell whether it is known', async () => {
  const server = onboarding({ [MAIL]: () => undefined });
  const app = await openApp('/register', server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Email address/ }), ' gul@mail.test ');
  await app.user.click(screen.getByRole('button', { name: 'Send the link' }));
  expect(await screen.findByText('If this address can be used, an email with a link is on its way to it.')).toBeInTheDocument();
  expect(server.sent(MAIL)).toEqual([{ email: 'gul@mail.test', locale: 'en' }]);
  expect(screen.getByText('gul@mail.test')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Change' }));
  expect(await screen.findByRole('textbox', { name: /^Email address/ })).toHaveValue(' gul@mail.test ');
});

test('a new person chooses a name and a password and goes on to the organization', async () => {
  const server = onboarding({ [PREVIEW]: () => ({ email: 'gul@mail.test', hasAccount: false }), [CONFIRM]: () => undefined });
  const app = await openApp(CONFIRM_PAGE, server);
  expect(await screen.findByText('The address gul@mail.test is confirmed.')).toBeInTheDocument();
  await app.user.type(screen.getByRole('textbox', { name: /^Your name/ }), 'Gül Kaya');
  await app.user.type(screen.getByLabelText(/^Password/), PASSWORD);
  await app.user.click(screen.getByRole('button', { name: 'Continue' }));
  expect(await screen.findByText('You go on as Gül Kaya (gul@mail.test).')).toBeInTheDocument();
  expect(app.address()).toMatch(/^\/organizations\/new\?attempt=[\da-f-]{36}$/);
  expect(server.sent(PREVIEW)).toEqual([{ code: REGISTRATION_CODE }]);
  expect(server.sent(CONFIRM)).toEqual([
    { code: REGISTRATION_CODE, displayName: 'Gül Kaya', password: PASSWORD, mfaCode: null, recoveryCode: null },
  ]);
});

test('an account that exists asks for its password and its second factor', async () => {
  let tries = 0;
  const server = onboarding({
    [PREVIEW]: () => ({ email: 'gul@mail.test', hasAccount: true }),
    [CONFIRM]: () => (++tries === 1 ? problem(400, 'auth.mfa_required') : undefined),
  });
  const app = await openApp(CONFIRM_PAGE, server);
  await app.user.type(await screen.findByLabelText(/^Password/), PASSWORD);
  expect(screen.queryByRole('textbox', { name: /^Your name/ })).toBeNull();
  await app.user.click(screen.getByRole('button', { name: 'Continue' }));
  await app.user.type(await screen.findByRole('textbox', { name: /code/i }), '123456');
  await app.user.click(screen.getByRole('button', { name: 'Continue' }));
  expect(await screen.findByText('You go on as Gül Kaya (gul@mail.test).')).toBeInTheDocument();
  expect(server.sent(CONFIRM).at(-1)).toEqual(
    { code: REGISTRATION_CODE, displayName: null, password: PASSWORD, mfaCode: '123456', recoveryCode: null },
  );
});

test('a used link leads to a new email', async () => {
  await openApp(CONFIRM_PAGE, onboarding({ [PREVIEW]: () => problem(400, 'registration.invalid') }));
  await expectAlert('This link is not valid any more. Ask for a new email.');
  expect(screen.getByRole('link', { name: 'Ask for a new email' })).toHaveAttribute('href', '/register');
});

test('nothing is possible before the address is confirmed', async () => {
  await openApp(NEW_PAGE, onboarding({ [STATE]: () => problem(403, 'onboarding.address_required') }));
  await expectAlert('Confirm your email address first.');
  expect(screen.getByRole('link', { name: 'Open an organization' })).toHaveAttribute('href', '/register');
  expect(screen.queryByRole('textbox')).toBeNull();
});

test('a second try after a lost connection carries the key of the first one', async () => {
  let tries = 0;
  const server = onboarding({
    [OPEN]: () => {
      if (++tries === 1) {
        throw new TypeError('The connection is lost');
      }
      return Response.json(OPENED, { status: 201 });
    },
  });
  const app = await openApp(NEW_PAGE, server);
  await fillOrganization(app);
  await app.user.click(screen.getByRole('button', { name: 'Open the organization' }));
  await waitFor(() => expect(server.sent(OPEN)).toHaveLength(1));
  expect(await screen.findByRole('textbox', { name: /^Name of the organization/ })).toHaveValue(' West Clinic ');
  await app.user.click(await screen.findByRole('button', { name: 'Open the organization' }));
  expect(await screen.findByText('West Clinic is ready, and you are its administrator.')).toBeInTheDocument();
  expect(screen.getByText(`The short name for signing in is ${OPENED.slug}. Write it down.`)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Sign in to West Clinic' })).toHaveAttribute('href', `/sign-in?organization=${OPENED.slug}`);
  expect(server.calls.filter(({ route }) => route === OPEN).map(({ headers }) => headers.get('Idempotency-Key'))).toEqual([ATTEMPT, ATTEMPT]);
  expect(server.sent(OPEN)[1]).toMatchObject({ name: 'West Clinic', sector: 'Healthcare', facilityName: 'Main building' });
});

test('a loaded page shows what the attempt has opened and offers no second organization', async () => {
  const server = onboarding({ [STATE]: () => founder({ opened: OPENED }) });
  await openApp(NEW_PAGE, server);
  expect(await screen.findByText('West Clinic is ready, and you are its administrator.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Open the organization' })).toBeNull();
  expect(server.asked(STATE)).toEqual([`attempt=${ATTEMPT}`]);
});

test('an invited person sees the invitation first and joins', async () => {
  const server = onboarding({ [STATE]: () => founder({ invitations: [INVITED] }), [JOIN]: () => ({ ...OPENED, name: 'East Hotel', slug: 'east' }) });
  const app = await openApp(NEW_PAGE, server);
  expect(await screen.findByRole('heading', { name: 'You are invited' })).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Join East Hotel' }));
  expect(await screen.findByText('You are a member of East Hotel now.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Sign in to East Hotel' })).toHaveAttribute('href', '/sign-in?organization=east');
  expect(server.sent(OPEN)).toEqual([]);
});

test('the limit is told and the form keeps its values', async () => {
  const app = await openApp(NEW_PAGE, onboarding({ [OPEN]: () => problem(409, 'onboarding.limit_reached') }));
  await fillOrganization(app);
  await app.user.click(screen.getByRole('button', { name: 'Open the organization' }));
  await expectAlert('You have opened several organizations recently.');
  expect(screen.getByRole('textbox', { name: /^First site/ })).toHaveValue('Main building');
});

test('the registration of another person ends, and the signed-in one goes on', async () => {
  let tries = 0;
  const server = onboarding({
    'GET /me': account(), [STATE]: () => (++tries === 1 ? problem(403, 'onboarding.other_person') : founder({ displayName: 'Ada Yılmaz' })),
  });
  const app = await openApp(NEW_PAGE, server);
  await expectAlert('Another person had started a registration in this browser.');
  await app.user.click(await screen.findByRole('button', { name: 'Continue' }));
  expect(await screen.findByText('You go on as Ada Yılmaz (gul@mail.test).')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'End the registration on this device' })).toBeNull();
});

test('a person without an organization ends the registration on a shared device', async () => {
  const server = onboarding({ [END]: () => undefined });
  const app = await openApp(NEW_PAGE, server);
  await app.user.click(await screen.findByRole('button', { name: 'End the registration on this device' }));
  await waitFor(() => expect(app.address()).toBe('/sign-in'));
  expect(server.sent(END)).toHaveLength(1);
});

test('the tour shows what the records say, closes and comes back', async () => {
  let isOpen = true;
  const steps = [
    { step: 'Locations', isDone: true }, { step: 'People', isDone: false }, { step: 'Import', isDone: false }, { step: 'Labels', isDone: false },
  ];
  const server = new FakeApi({
    'GET /me': administrator(),
    [`GET ${TOUR}`]: () => ({ isOpen, steps }),
    [`PUT ${TOUR}`]: (body) => {
      ({ isOpen } = body as { isOpen: boolean });
      return { isOpen, steps };
    },
    [`GET /orgs/${NORTH.id}/settings`]: () => ({
      name: NORTH.name, slug: NORTH.slug, defaultLocale: 'en', timeZone: NORTH.timeZone, logoId: null, version: 1,
    }),
    [`GET /orgs/${NORTH.id}/settings/setup-steps`]: () => [],
  });
  const app = await openApp('/', server);
  const list = await screen.findByRole('list', { name: 'Next steps' });
  const items = within(list).getAllByRole('listitem').map((item) => item.textContent);
  expect(items.map((text) => text.includes('Done'))).toEqual([true, false, false, false]);
  expect(within(list).getByRole('link', { name: /Invite people/ })).toHaveAttribute('href', '/admin/invitations');
  await app.user.click(screen.getByRole('button', { name: 'Hide these steps' }));
  await waitFor(() => expect(screen.queryByRole('list', { name: 'Next steps' })).toBeNull());
  await app.router.navigate('/admin/organization');
  await app.user.click(await screen.findByRole('button', { name: 'Show the next steps on the start page' }));
  await waitFor(() => expect(server.sent(`PUT ${TOUR}`)).toEqual([{ isOpen: false }, { isOpen: true }]));
});

test('a member without the settings sees no tour', async () => {
  const server = new FakeApi({ 'GET /me': account() });
  await openApp('/', server);
  await screen.findByRole('heading', { name: 'Your account' });
  expect(server.asked(`GET ${TOUR}`)).toEqual([]);
});
