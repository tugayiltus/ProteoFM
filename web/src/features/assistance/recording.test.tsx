// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FULL, HEARD, notHeard, onRecording, TRANSCRIPTS } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';
import { LEAK, SCANNED } from '../../../test/requests';
import { giveMicrophone, giveSound, takeSound } from '../../../test/sound';
import { WATER } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const PAGE = `/portal/requests/new?asset=${BOOSTER.id}`;
const KEEP = `POST ${TRANSCRIPTS}`;
const CONFIRM = `POST ${TRANSCRIPTS}/${HEARD.id}/confirm`;
const PLAIN = `POST ${ORG}/requests`;
const WRITTEN = 'A machine wrote these words from your recording.';

const portal = (more: Record<string, Handler | Reply> = {}, transcript = HEARD) => onRecording(new FakeApi({
  'GET /me': account({ permissions: (['CreateRequests', 'ViewAssetNames'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${ORG}/requests/assets/${BOOSTER.id}`]: () => SCANNED,
  [`GET ${ORG}/requests/mine/${LEAK.id}`]: () => LEAK,
  [`GET ${ORG}/requests/mine`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [CONFIRM]: () => Response.json(LEAK, { status: 201 }),
  [PLAIN]: () => Response.json(LEAK, { status: 201 }),
}), transcript).on(more);

type App = Awaited<ReturnType<typeof openApp>>;

const press = ({ user }: App, name: string) => user.click(screen.getByRole('button', { name }));
const description = () => screen.getByRole<HTMLTextAreaElement>('textbox', { name: /^Description/ });
const chooseCategory = async ({ user }: App) => chooseEntry(user, await screen.findByRole('combobox', { name: /^Category/ }), 'Water');
const chooseSound = async ({ user }: App) => user.upload(
  await screen.findByLabelText(/^Sound file/, { selector: 'input[type=file]' }), chosenFile('leak.ogg', 'audio/ogg'),
);

/** Opens the form with a chosen category and a chosen sound file, and asks the machine for the words. */
async function listen(server: FakeApi, typed = '') {
  const app = await openApp(PAGE, server);
  await chooseCategory(app);
  if (typed) {
    await app.user.type(description(), typed);
  }

  await chooseSound(app);
  await press(app, 'Write the words down');
  return app;
}

beforeEach(giveSound);
afterEach(takeSound);

test('a recording becomes words that a person corrects, and sending the request confirms them', async () => {
  giveMicrophone();
  const server = portal();
  const app = await openApp(PAGE, server);
  await chooseCategory(app);
  await press(app, 'Record sound');
  await app.user.click(await screen.findByRole('button', { name: 'Stop the recording' }));
  expect(await screen.findByRole('button', { name: /^Listen to \d+-recording\.m4a$/ })).toBeInTheDocument();
  // Nothing leaves the computer before the person asks for it.
  expect(server.sent(KEEP)).toEqual([]);
  await press(app, 'Write the words down');
  expect(await screen.findByText(WRITTEN)).toBeInTheDocument();
  await waitFor(() => expect(description()).toHaveValue(HEARD.text));
  await app.user.clear(description());
  await app.user.type(description(), 'The pump in the boiler room leaks.');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(`/portal/requests/${LEAK.id}`));
  expect(server.asked(KEEP)[0]).toContain(`language=en&categoryId=${WATER.id}`);
  expect(server.sent(CONFIRM)).toEqual([{
    version: HEARD.version,
    request: {
      facilityId: SITE.id, locationId: null, assetId: BOOSTER.id, categoryId: WATER.id, title: 'Leak',
      description: 'The pump in the boiler room leaks.',
    },
  }]);
  expect(server.sent(PLAIN)).toEqual([]);
});

test('the words of the machine come after what was typed, and only once', async () => {
  await listen(portal(), 'Since Monday.');
  await waitFor(() => expect(description()).toHaveValue(`Since Monday.\n${HEARD.text}`));
  expect(await screen.findByText(WRITTEN)).toBeInTheDocument();
  expect(description()).toHaveValue(`Since Monday.\n${HEARD.text}`);
});

test('a machine that still writes is asked again', async () => {
  let isDone = false;
  await listen(portal({ [`GET ${TRANSCRIPTS}/${HEARD.id}`]: () => (isDone ? HEARD : { ...notHeard('Waiting'), version: 1 }) }));
  expect(await screen.findByText('The machine is writing the words down. You can go on typing.')).toBeInTheDocument();
  isDone = true;
  expect(await screen.findByText(WRITTEN, undefined, { timeout: 8000 })).toBeInTheDocument();
});

test.each([
  ['Off', 'Your organization has not turned on a machine for recordings.'],
  ['Withheld', 'This recording was not sent to a machine, because its subject is sensitive or not chosen.'],
  ['Failed', 'The machine could not write the words down.'],
] as const)('a recording that is %s says so, and the request goes on with typed text', async (state, sentence) => {
  const server = portal({}, notHeard(state));
  const app = await listen(server, 'It drips.');
  expect(await screen.findByText(sentence)).toBeInTheDocument();
  expect(screen.getByText('Your recording is kept. Write the text yourself.')).toBeInTheDocument();
  expect(description()).toHaveValue('It drips.');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(CONFIRM)).toMatchObject([{ request: { description: 'It drips.' } }]));
});

test('a recording that never went to the machine goes along with the request, and a second try sends it only once', async () => {
  let tries = 0;
  const server = portal({
    [CONFIRM]: () => {
      tries += 1;
      return tries === 1 ? problem(503, 'unavailable') : Response.json(LEAK, { status: 201 });
    },
  });
  const app = await openApp(PAGE, server);
  await chooseCategory(app);
  await chooseSound(app);
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await app.user.type(description(), 'It drips.');
  await press(app, 'Send the request');
  expect(await screen.findByRole('alert')).toBeInTheDocument();
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(`/portal/requests/${LEAK.id}`));
  expect(server.sent(KEEP)).toHaveLength(1);
});

test('after a refusal the next try takes the version of that moment', async () => {
  let version = 1;
  const server = portal({
    [`GET ${TRANSCRIPTS}/${HEARD.id}`]: () => ({ ...notHeard('Off'), version }),
    [CONFIRM]: () => {
      if (version > 1) {
        return Response.json(LEAK, { status: 201 });
      }

      // The machine finishes right after the refusal.
      version = 2;
      return problem(422, 'field_rule.evidence_required');
    },
  }, notHeard('Off'));
  const app = await listen(server, 'It drips.');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await press(app, 'Send the request');
  expect(await screen.findByRole('alert')).toBeInTheDocument();
  await press(app, 'Send the request');
  await waitFor(() => expect(app.address()).toBe(`/portal/requests/${LEAK.id}`));
  expect(server.sent(CONFIRM)).toMatchObject([{ version: 1 }, { version: 2 }]);
});

test('without a category the machine is not asked, and the page says why', async () => {
  const app = await openApp(PAGE, portal());
  await chooseSound(app);
  expect(screen.getByText('Choose a category first. Recordings of a sensitive one do not go to a machine.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Write the words down' })).toHaveAttribute('aria-disabled', 'true');
  await chooseCategory(app);
  await waitFor(() => expect(screen.getByRole('button', { name: 'Write the words down' })).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a refused microphone is told, and nothing typed is lost', async () => {
  giveMicrophone().mockRejectedValue(new DOMException('Refused', 'NotAllowedError'));
  const server = portal();
  const app = await openApp(PAGE, server);
  await chooseCategory(app);
  await app.user.type(description(), 'It drips.');
  await press(app, 'Record sound');
  expect(await screen.findByText(/^The browser may not use the microphone\./)).toBeInTheDocument();
  expect(description()).toHaveValue('It drips.');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(PLAIN)).toMatchObject([{ description: 'It drips.' }]));
  expect(server.sent(KEEP)).toEqual([]);
});

test('a refused recording can be thrown away, and the text is sent without it', async () => {
  const server = portal({ [KEEP]: () => FULL });
  const app = await listen(server, 'It drips.');
  await expectAlert('You have ten recordings that are not sent yet.');
  await press(app, 'Throw it away');
  expect(await screen.findByLabelText(/^Sound file/, { selector: 'input[type=file]' })).toBeInTheDocument();
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Leak');
  await press(app, 'Send the request');
  await waitFor(() => expect(server.sent(PLAIN)).toMatchObject([{ description: 'It drips.' }]));
});

test('a kept recording is thrown away on the server too, and its words stay with the person', async () => {
  const server = portal();
  const app = await listen(server);
  await screen.findByText(WRITTEN);
  await press(app, 'Throw it away');
  await waitFor(() => expect(server.sent(`DELETE ${TRANSCRIPTS}/${HEARD.id}`)).toHaveLength(1));
  await waitFor(() => expect(screen.queryByText(WRITTEN)).toBeNull());
  expect(description()).toHaveValue(HEARD.text);
});
