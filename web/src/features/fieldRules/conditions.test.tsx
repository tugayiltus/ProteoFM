// @vitest-environment jsdom
import { Blob as NodeBlob, File as NodeFile } from 'node:buffer';
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import {
  conditionAnswers, DEVICE_PLACE, HEAR_PUMP, LIVE_PICTURE, LONG_NOTE, NEAR_SITE, openCondition, placed, PRESSURE, READ_PLAN, SIGN, WATCH_VIDEO,
} from '../../../test/fieldRules';
import { chosenFile, PHOTO } from '../../../test/files';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { NIGHT } from '../../../test/teams';
import { CLOSURE_CODES, WATER, WORK_TYPES } from '../../../test/workCatalog';
import { JOB, MEASURED, sideRoutes, WORK_HISTORY } from '../../../test/workOrders';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import type { FieldConditionItem } from './conditions';

// jsdom cannot draw. What the pictures look like is tried in the browser tests.
vi.mock('../evidence/pictures', async (original) => ({
  ...await original<object>(),
  newPaper: () => ({ canvas: {}, paper: { drawImage: () => undefined } }),
  bytesOf: () => Promise.resolve(new Blob(['pixels'], { type: 'image/jpeg' })),
}));
vi.mock('../evidence/signaturePicture', async (original) => ({
  ...await original<object>(),
  pictureOfName: (name: string) => Promise.resolve(new File([name], 'signature-typed.png', { type: 'image/png' })),
}));

const ORG = `/orgs/${NORTH.id}`;
const WORK = `${ORG}/work-orders/${JOB.id}`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const FILES = `POST ${WORK}/files`;
const NEW_FILE = '0199b3a0-0000-7000-8000-0000000f4f01';
/** The same work for the person who plans it and does not do it. */
const PLANNED: WorkOrderDetails = { ...JOB, canEdit: true, canWork: false };

const items = (all: object[]) => ({ items: all, total: all.length });
const proofOf = ({ id }: FieldConditionItem) => `POST ${WORK}/field-conditions/${id}/proof`;
const positionOf = ({ id }: FieldConditionItem) => `POST ${WORK}/field-conditions/${id}/position`;

const field = (conditions: readonly FieldConditionItem[], { job = JOB, measured, more = {} }: {
  job?: WorkOrderDetails;
  measured?: FieldConditionItem;
  more?: Record<string, Handler>;
} = {}) => new FakeApi({
  'GET /me': account({ permissions: (['ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'] as const).map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${WORK}`]: () => job,
  [`GET ${WORK}/history`]: () => items(WORK_HISTORY),
  [`GET ${WORK}/time-entries`]: () => items([MEASURED]),
  [`GET ${WORK}/files`]: () => items([PHOTO]),
  ...sideRoutes(WORK),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => items([...WORK_TYPES]),
  [`GET ${ORG}/request-categories`]: () => items([WATER]),
  [`GET ${ORG}/closure-codes`]: () => items(CLOSURE_CODES),
  [FILES]: () => ({ ...PHOTO, id: NEW_FILE }),
  ...conditionAnswers(WORK, conditions, measured),
  ...more,
});

const condition = async (name: string) => within(await screen.findByRole('group', { name }));

/** Gives the browser a device that jsdom does not have. */
const give = (name: 'geolocation' | 'mediaDevices', value: object) => Object.defineProperty(navigator, name, { configurable: true, value });

function givePlace() {
  const getCurrentPosition = vi.fn((found: PositionCallback) => (
    found({ coords: DEVICE_PLACE, timestamp: Date.parse('2026-12-24T11:00:00Z') } as unknown as GeolocationPosition)
  ));
  give('geolocation', { getCurrentPosition });
  return getCurrentPosition;
}

function giveStream() {
  const stop = vi.fn();
  const getUserMedia = vi.fn(() => Promise.resolve({ getTracks: () => [{ stop }] }));
  give('mediaDevices', { getUserMedia });
  return { stop, getUserMedia };
}

const refuseDevice = () => give('mediaDevices', { getUserMedia: () => Promise.reject(new DOMException('Refused', 'NotAllowedError')) });

beforeEach(() => {
  // Vitest cannot send a file of jsdom as a request body.
  vi.stubGlobal('File', NodeFile);
  vi.stubGlobal('Blob', NodeBlob);
});

afterEach(() => {
  vi.unstubAllGlobals();
  Reflect.deleteProperty(navigator, 'geolocation');
  Reflect.deleteProperty(navigator, 'mediaDevices');
});

test('the work names what each stage still asks for, and work without rules names nothing', async () => {
  const group = openCondition('f409', { stage: 'Start', kind: 'AllowedGroups', subject: NIGHT.name, refusal: 'field_rule.wrong_group' });
  const { unmount } = await openApp(PAGE, field([group, READ_PLAN, SIGN], { job: { ...JOB, status: 'Assigned' } }));
  expect(await screen.findByRole('heading', { name: 'Rules: Start' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'Rules: Each step' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'Rules: Hand-in' })).toBeInTheDocument();
  expect((await condition('Allowed teams and departments')).getByText('Your team or department may not do this work.')).toBeInTheDocument();
  // The work has not started, so nothing of the later stages can be recorded yet.
  expect(screen.queryByRole('button', { name: 'I have read it' })).toBeNull();
  unmount();
  await openApp(PAGE, field([]));
  await screen.findByRole('table', { name: 'Recorded time' });
  expect(screen.queryByRole('heading', { name: /^Rules:/ })).toBeNull();
});

test('a refused camera is said, records nothing and leaves the condition open', async () => {
  refuseDevice();
  const server = field([LIVE_PICTURE]);
  const { user } = await openApp(PAGE, server);
  const picture = await condition('Picture with the camera');
  expect(picture.queryByText('Add a picture from the device')).toBeNull();
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  await expectAlert('The browser may not use the camera.');
  expect(picture.getByText('Still open')).toBeInTheDocument();
  expect(screen.queryByText('Fulfilled')).toBeNull();
  expect(server.sent(FILES)).toEqual([]);
  expect(server.sent(proofOf(LIVE_PICTURE))).toEqual([]);
});

test('a picture with the camera counts, and the page says that its source is not proven', async () => {
  const { stop, getUserMedia } = giveStream();
  const server = field([LIVE_PICTURE]);
  const { user } = await openApp(PAGE, server);
  const picture = await condition('Picture with the camera');
  expect(getUserMedia).not.toHaveBeenCalled();
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  const video = await picture.findByLabelText('What the camera shows');
  expect(picture.getByRole('button', { name: 'Take the picture' })).toHaveAttribute('aria-disabled', 'true');
  fireEvent.loadedMetadata(video);
  await user.click(picture.getByRole('button', { name: 'Take the picture' }));
  expect(await picture.findByText('Fulfilled')).toBeInTheDocument();
  expect(picture.getByText(/The app cannot prove where it comes from\.$/)).toBeInTheDocument();
  expect(server.sent(FILES)).toEqual([{ type: 'image/jpeg', text: 'pixels' }]);
  expect(server.sent(proofOf(LIVE_PICTURE))).toEqual([{ fileId: NEW_FILE, origin: 'Camera' }]);
  expect(stop).toHaveBeenCalled();
});

test('a camera that is opened again takes no picture before it shows something', async () => {
  giveStream();
  const { user } = await openApp(PAGE, field([LIVE_PICTURE]));
  const picture = await condition('Picture with the camera');
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  fireEvent.loadedMetadata(await picture.findByLabelText('What the camera shows'));
  expect(picture.getByRole('button', { name: 'Take the picture' })).not.toHaveAttribute('aria-disabled', 'true');
  await user.click(picture.getByRole('button', { name: 'Close the camera' }));
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  expect(await picture.findByRole('button', { name: 'Take the picture' })).toHaveAttribute('aria-disabled', 'true');
});

test('a picture whose proof was not saved is sent again without a second upload', async () => {
  giveStream();
  let tries = 0;
  const { [proofOf(LIVE_PICTURE)]: save, ...others } = conditionAnswers(WORK, [LIVE_PICTURE]);
  const server = field([], { more: { ...others, [proofOf(LIVE_PICTURE)]: (...call) => (++tries === 1 ? problem(500, 'unknown') : save?.(...call)) } });
  const { user } = await openApp(PAGE, server);
  const picture = await condition('Picture with the camera');
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  fireEvent.loadedMetadata(await picture.findByLabelText('What the camera shows'));
  await user.click(picture.getByRole('button', { name: 'Take the picture' }));
  // The picture is not lost without a question.
  await user.click(await picture.findByRole('button', { name: 'Take a new picture' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Take a new picture' }));
  expect(question.getByText('The picture was not sent yet and will be lost.')).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Cancel' }));
  await user.click(await picture.findByRole('button', { name: 'Send the picture again' }));
  expect(await picture.findByText('Fulfilled')).toBeInTheDocument();
  expect(server.sent(FILES)).toHaveLength(1);
});

test('a picture from the gallery is kept but does not count as a live one', async () => {
  refuseDevice();
  const server = field([LIVE_PICTURE]);
  const { user, container } = await openApp(PAGE, server);
  const picture = await condition('Picture with the camera');
  await user.click(picture.getByRole('button', { name: 'Open the camera' }));
  await picture.findByText('Add a picture from the device');
  const group = screen.getByRole('group', { name: 'Picture with the camera' });
  const input = [...container.querySelectorAll<HTMLInputElement>('input[type=file]')].find((one) => group.contains(one));
  await user.upload(input as HTMLInputElement, chosenFile('old.jpg', 'image/jpeg'));
  await user.click(picture.getByRole('button', { name: 'Upload' }));
  await expectAlert('nothing proves that it is new. This rule is still open.');
  expect(server.sent(proofOf(LIVE_PICTURE))).toEqual([{ fileId: NEW_FILE, origin: 'Gallery' }]);
  expect(picture.getByText('Still open')).toBeInTheDocument();
  expect(picture.queryByText('Fulfilled')).toBeNull();
});

test.each([
  ['Inside', 100, 'Fulfilled', null],
  ['Outside', 450, 'Still open', 'You are too far away for this work.'],
  ['Uncertain', 295, 'Not certain', 'Your place is not certain. Measure again or ask for a review.'],
] as const)('at a border of 300 m a place %s, %i m away, is shown as the server decided', async (outcome, distance, state, refusal) => {
  const getCurrentPosition = givePlace();
  const server = field([NEAR_SITE], { measured: placed(outcome, distance, 20) });
  const { user } = await openApp(PAGE, server);
  const place = await condition('Being at the place');
  expect(place.getByText('At most 300 m from the center of the site')).toBeInTheDocument();
  // The place is measured when the button is pressed, and never before.
  expect(getCurrentPosition).not.toHaveBeenCalled();
  await user.click(place.getByRole('button', { name: 'Confirm my place' }));
  expect(await place.findByText(state)).toBeInTheDocument();
  expect(place.getByText(new RegExp(`${distance} m away, accurate to ±20 m$`))).toBeInTheDocument();
  if (refusal) {
    expect(place.getByText(refusal)).toBeInTheDocument();
    expect(place.queryByText('Fulfilled')).toBeNull();
  }

  expect(place.getByRole('button', { name: 'Measure again' })).toBeInTheDocument();
  expect(getCurrentPosition).toHaveBeenCalledTimes(1);
  expect(server.sent(positionOf(NEAR_SITE))).toEqual([{
    latitude: DEVICE_PLACE.latitude, longitude: DEVICE_PLACE.longitude, accuracyMeters: 20, measuredAt: '2026-12-24T11:00:00.000Z',
  }]);
});

test('a refused position is said and sends nothing', async () => {
  give('geolocation', { getCurrentPosition: (_: unknown, failed: (error: { code: number }) => void) => failed({ code: 1 }) });
  const server = field([NEAR_SITE]);
  const { user } = await openApp(PAGE, server);
  const place = await condition('Being at the place');
  await user.click(place.getByRole('button', { name: 'Confirm my place' }));
  await expectAlert('The browser may not use the place.');
  expect(place.getByText('Still open')).toBeInTheDocument();
  expect(server.sent(positionOf(NEAR_SITE))).toEqual([]);
});

test.each([
  ['Document read', READ_PLAN, 'Escape plan', 'I have read it'],
  ['Video watched', WATCH_VIDEO, 'Ladder safety', 'I have watched it'],
] as const)('%s is a statement of the person', async (name, wanted, subject, button) => {
  const server = field([wanted]);
  const { user } = await openApp(PAGE, server);
  const statement = await condition(name);
  expect(statement.getByText(subject)).toBeInTheDocument();
  await user.click(statement.getByRole('button', { name: button }));
  expect(await statement.findByText('Fulfilled')).toBeInTheDocument();
  expect(statement.queryByRole('button')).toBeNull();
  expect(server.sent(proofOf(wanted))).toEqual([{}]);
});

test('a sound is recorded with the microphone and added to the work', async () => {
  const { stop } = giveStream();
  class Recorder {
    static isTypeSupported = (type: string) => type === 'audio/mp4';
    ondataavailable: ((event: { data: Blob }) => void) | null = null;
    onstop: (() => void) | null = null;
    start = () => undefined;
    stop = () => {
      this.ondataavailable?.({ data: new Blob(['hum']) });
      this.onstop?.();
    };
  }
  vi.stubGlobal('MediaRecorder', Recorder);
  const server = field([HEAR_PUMP]);
  const { user } = await openApp(PAGE, server);
  const sound = await condition('Sound recording');
  await user.click(sound.getByRole('button', { name: 'Start the recording' }));
  expect(await sound.findByText('The microphone is recording. It stops after 10 minutes.')).toBeInTheDocument();
  await user.click(sound.getByRole('button', { name: 'Stop and send the recording' }));
  await waitFor(() => expect(server.sent(FILES)).toEqual([{ type: 'audio/mp4', text: 'hum' }]));
  expect(stop).toHaveBeenCalled();
});

test.each(['when it is made', 'when it starts', 'while it runs'])('a recorder that fails %s closes the microphone and says so', async (moment) => {
  const { stop } = giveStream();
  const made: Recorder[] = [];
  class Recorder {
    static isTypeSupported = () => true;
    ondataavailable: ((event: { data: Blob }) => void) | null = null;
    onstop: (() => void) | null = null;
    onerror: ((event: Event) => void) | null = null;
    constructor() {
      if (moment === 'when it is made') {
        throw new DOMException('No encoder', 'NotSupportedError');
      }

      made.push(this);
    }

    start = () => {
      if (moment === 'when it starts') {
        throw new DOMException('No encoder', 'NotSupportedError');
      }
    };
  }
  vi.stubGlobal('MediaRecorder', Recorder);
  const server = field([HEAR_PUMP]);
  const { user } = await openApp(PAGE, server);
  const sound = await condition('Sound recording');
  await user.click(sound.getByRole('button', { name: 'Start the recording' }));
  if (moment === 'while it runs') {
    await sound.findByRole('button', { name: 'Stop and send the recording' });
    // A browser reports the error first and then stops the recorder itself.
    act(() => {
      made[0]?.onerror?.(new Event('error'));
      made[0]?.onstop?.();
    });
  }

  await expectAlert('No microphone can be used here. Nothing is recorded.');
  expect(stop).toHaveBeenCalled();
  expect(await sound.findByRole('button', { name: 'Start the recording' })).toBeInTheDocument();
  expect(server.sent(FILES)).toEqual([]);
});

test('a refused microphone is said, and a browser that cannot record offers a file only', async () => {
  const server = field([HEAR_PUMP]);
  const { unmount } = await openApp(PAGE, server);
  const sound = await condition('Sound recording');
  expect(sound.getByText('Add a sound file')).toBeInTheDocument();
  expect(sound.queryByRole('button', { name: 'Start the recording' })).toBeNull();
  unmount();
  refuseDevice();
  vi.stubGlobal('MediaRecorder', { isTypeSupported: () => true });
  const { user } = await openApp(PAGE, server);
  await user.click((await condition('Sound recording')).getByRole('button', { name: 'Start the recording' }));
  await expectAlert('The browser may not use the microphone.');
  expect(server.sent(FILES)).toEqual([]);
});

test('the reporting person signs, also with a typed name', async () => {
  const server = field([SIGN]);
  const { user } = await openApp(PAGE, server);
  const signature = await condition('Signature of the reporting person');
  await user.click(signature.getByRole('button', { name: 'Get the signature' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Get the signature' }));
  expect(dialog.getByText(new RegExp(`^I reported this problem .*${JOB.number}, ${JOB.title}$`))).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Draw the signature or type the name first.')).toBeInTheDocument();
  expect(server.sent(FILES)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Type the name' }));
  await user.type(dialog.getByRole('textbox', { name: /^Full name/ }), 'Ece Arslan');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await signature.findByText('Fulfilled')).toBeInTheDocument();
  expect(server.sent(FILES)).toEqual([{ type: 'image/png', text: 'Ece Arslan' }]);
  expect(server.asked(FILES)[0]).toMatch(/signature-typed\.png$/);
  expect(server.sent(proofOf(SIGN))).toEqual([{ fileId: NEW_FILE }]);
});

test('a measurement counts only with the unit that the person has confirmed', async () => {
  const server = field([PRESSURE]);
  const { user } = await openApp(PAGE, server);
  const measurement = await condition('Final measurement');
  await user.click(measurement.getByRole('button', { name: 'Enter the measurement' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Enter the measurement' }));
  const unit = dialog.getByRole('combobox', { name: /^Unit on the instrument/ });
  await user.type(dialog.getByRole('spinbutton', { name: /^Pressure/ }), '4.2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  // Nothing is chosen in advance, so the value alone is not enough.
  await waitFor(() => expect(unit).toHaveAccessibleDescription(/Fill in this field\./));
  expect(server.sent(proofOf(PRESSURE))).toEqual([]);
  await user.click(unit);
  await user.click(await listOf(unit).findByRole('option', { name: 'kPa', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Confirm the unit that is asked for.');
  expect(measurement.getByText('Still open')).toBeInTheDocument();
  await user.click(unit);
  await user.click(await listOf(unit).findByRole('option', { name: 'bar', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await measurement.findByText('Fulfilled')).toBeInTheDocument();
  expect(server.sent(proofOf(PRESSURE))).toEqual([{ value: 4.2, unit: 'Kilopascal' }, { value: 4.2, unit: 'Bar' }]);
});

test('the dialog for the hand-in names what is missing and how long the solution has to be', async () => {
  const { user } = await openApp(PAGE, field([READ_PLAN, LONG_NOTE, PRESSURE, { ...SIGN, isMet: true, refusal: null }]));
  expect((await condition('Description of the solution')).getByText('You write it when you submit the work.')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Submit for review' }));
  const dialog = within(await screen.findByRole('dialog'));
  // The step has its own check in the inspection, so it is not named here.
  expect(dialog.getByText('Still missing before you can hand in: Final measurement')).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^What was done\?/ })).toHaveAccessibleDescription(/At least 40 characters/);
});

test.each([
  ['Accept the place', true],
  ['Refuse the place', false],
] as const)('a planner can decide about an uncertain place: %s', async (name, accept) => {
  const uncertain = placed('Uncertain', 295, 20);
  const review = `POST ${WORK}/field-conditions/${uncertain.id}/review`;
  const server = field([uncertain], { job: PLANNED, more: { [review]: () => PLANNED } });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const place = await condition('Being at the place');
  expect(place.queryByRole('button', { name: 'Measure again' })).toBeNull();
  await user.click(place.getByRole('button', { name }));
  const dialog = within(await screen.findByRole('dialog', { name }));
  await user.click(dialog.getByRole('button', { name }));
  const reason = dialog.getByRole('textbox', { name: /^Reason/ });
  await waitFor(() => expect(reason).toHaveAccessibleDescription(/Fill in this field\./));
  expect(server.sent(review)).toEqual([]);
  await user.type(reason, ' Seen by the guard ');
  await user.click(dialog.getByRole('button', { name }));
  await waitFor(() => expect(server.sent(review)).toEqual([{
    version: JOB.version, checkId: uncertain.place?.id, accept, reason: 'Seen by the guard',
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('a planner releases one condition with a reason, and it is shown as released', async () => {
  const release = `POST ${WORK}/field-conditions/${LIVE_PICTURE.id}/release`;
  let now: FieldConditionItem[] = [LIVE_PICTURE, SIGN];
  const server = field([], { job: PLANNED, more: {
    [`GET ${WORK}/field-conditions`]: () => now,
    [release]: () => {
      now = [{ ...LIVE_PICTURE, isMet: true, refusal: null, isReleased: true, releaseReason: 'The camera is broken' }, SIGN];
      return PLANNED;
    },
  } });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const picture = await condition('Picture with the camera');
  await user.click(picture.getByRole('button', { name: 'Release from this rule' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Release from this rule' }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The camera is broken');
  await user.click(dialog.getByRole('button', { name: 'Release from this rule' }));
  expect(await picture.findByText('Released')).toBeInTheDocument();
  expect(picture.getByText('Released, because: The camera is broken')).toBeInTheDocument();
  expect(picture.queryByRole('button')).toBeNull();
  expect((await condition('Signature of the reporting person')).getByText('Still open')).toBeInTheDocument();
  expect(server.sent(release)).toEqual([{ version: JOB.version, reason: 'The camera is broken' }]);
});

test('nobody is offered a decision about work of their own', async () => {
  await openApp(`/work-orders/${JOB.id}`, field([placed('Uncertain', 295, 20)], { job: { ...PLANNED, canWork: true } }));
  const place = await condition('Being at the place');
  for (const name of ['Accept the place', 'Refuse the place', 'Release from this rule']) {
    expect(place.queryByRole('button', { name })).toBeNull();
  }
});

test('finished work shows what was recorded and asks for nothing', async () => {
  // The days that the rule names are over, so the server keeps only the outcome.
  const inside = placed('Inside', 100, 20);
  const place = { ...inside, place: inside.place && { ...inside.place, distanceMeters: null, accuracyMeters: null, measuredAt: null } };
  await openApp(`/work-orders/${JOB.id}`, field([place, LIVE_PICTURE], { job: { ...PLANNED, status: 'Closed' } }));
  expect((await condition('Being at the place')).getByText('Fulfilled')).toBeInTheDocument();
  const picture = await condition('Picture with the camera');
  expect(picture.queryByText('Still open')).toBeNull();
  expect(picture.queryByRole('button')).toBeNull();
  expect(alertText()).toBe('');
});
