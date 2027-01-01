// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, PHOTO } from '../../../test/files';
import { answered, DRY, evidence, INSPECTIONS, inspectionServer, LEAKING, OPEN, PICTURES, POSITION, signature, SIGNED } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { LEAKS } from '../../../test/procedures';
import type { Answer } from '../procedures/answers';

// jsdom has no canvas. How the pictures look is tested in the browser.
vi.mock('../evidence/signaturePicture', () => ({
  TYPED_SIGNATURE_NAME: 'signature-typed.png',
  pictureOfSignature: () => Promise.reject(new Error('Nobody draws in these tests.')),
  pictureOfName: () => Promise.resolve(chosenFile('signature-typed.png', 'image/png')),
}));

vi.mock('../evidence/pictures', async (original) => ({
  ...await original<object>(),
  openPhoto: () => Promise.resolve({ address: 'data:,', picture: new Image(), width: 2000, height: 1000 }),
  pictureWithMarks: () => Promise.resolve(chosenFile('pump-marked.jpg', 'image/jpeg')),
}));

const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PAGE = `/inspections/${OPEN.id}`;
const ONE = `${INSPECTIONS}/${OPEN.id}`;
const UPLOAD = `POST ${ONE}/evidence`;
const PIECE = evidence(0).id;
const SIGN = `POST ${ONE}/evidence/${PIECE}/sign`;
const PLACE = `PUT ${ONE}/answers/${POSITION}`;

const apiOf = (routes: Record<string, Handler | Reply>) => new FakeApi({ 'GET /me': TECHNICIAN, ...routes });
const question = async (name: string) => within(await screen.findByRole('group', { name }));
const pictures = () => question('Photos of the pump');
const signing = () => question('Signature of the technician');

/** jsdom has no device that knows where it is. */
const giveDevice = (getCurrentPosition: unknown) => {
  Object.defineProperty(navigator, 'geolocation', { value: { getCurrentPosition }, configurable: true });
};

afterEach(() => {
  Reflect.deleteProperty(navigator, 'geolocation');
});

test('a photo that is sent again after a lost answer has the same key, and then gets a note', async () => {
  const { routes, state } = inspectionServer();
  let isLost = true;
  const upload = routes[UPLOAD] as Handler;
  const api = apiOf({ ...routes, [UPLOAD]: (body, path, query) => {
    if (isLost) {
      isLost = false;
      throw new TypeError('Failed to fetch');
    }

    return upload(body, path, query);
  } });
  const { user } = await openApp(PAGE, api);
  await pictures();
  await user.upload(screen.getByLabelText(/Photos of the pump/, { selector: 'input[type=file]' }), chosenFile('seal.jpg', 'image/jpeg'));
  await user.click(await (await pictures()).findByRole('button', { name: 'Send the same file again' }));
  const piece = within(await screen.findByRole('group', { name: 'File seal.jpg' }));
  const calls = api.calls.filter(({ route }) => route === UPLOAD);
  expect(calls.map(({ query }) => new URLSearchParams(query).get('field'))).toEqual([PICTURES, PICTURES]);
  expect(calls[0]?.headers.get('Idempotency-Key')).toBeTruthy();
  expect(calls[1]?.headers.get('Idempotency-Key')).toBe(calls[0]?.headers.get('Idempotency-Key'));

  await user.type(piece.getByRole('textbox', { name: 'Note about this file' }), 'Wet below the seal');
  await user.click(piece.getByRole('button', { name: 'Save the note' }));
  await waitFor(() => expect(state.pieces[0]?.note).toBe('Wet below the seal'));
  await waitFor(() => expect(piece.queryByRole('button', { name: 'Save the note' })).not.toBeInTheDocument());
});

test('the marks of a photo are kept as data beside the copy, and a second try sends only them', async () => {
  const { routes, state } = inspectionServer({ pieces: [evidence(0)] });
  const keep = `PUT ${ONE}/evidence/${evidence(1).id}`;
  let isLost = true;
  const api = apiOf({
    ...routes,
    [`GET /orgs/${NORTH.id}/files/${PHOTO.id}/content`]: () => new Response('photo', { headers: { 'Content-Type': 'image/jpeg' } }),
    [keep]: (body, path, query) => {
      if (isLost) {
        isLost = false;
        throw new TypeError('Failed to fetch');
      }

      return (routes[keep] as Handler)(body, path, query);
    },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(within(await screen.findByRole('group', { name: `File ${PHOTO.name}` })).getByRole('button', { name: 'Draw on the photo' }));
  await user.click(await screen.findByRole('button', { name: 'Arrow' }));
  await user.click(screen.getByRole('button', { name: 'Place in the middle' }));
  const save = screen.getByRole('button', { name: 'Save the photo with the marks' });
  await user.click(save);
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();
  await user.click(save);

  const copy = within(await screen.findByRole('group', { name: 'File pump-marked.jpg' }));
  expect(await copy.findByText(/^Red, from /)).toBeInTheDocument();
  expect(api.asked(UPLOAD)).toHaveLength(1);
  expect(new URLSearchParams(api.asked(UPLOAD)[0]).get('originalId')).toBe(PIECE);
  const sent = api.calls.filter(({ route }) => route === keep);
  expect(sent).toHaveLength(2);
  expect(sent[1]?.body).toEqual({ version: 1, note: null, marks: [expect.objectContaining({ kind: 'Arrow', color: 'Red' })] });
  expect(sent[1]?.headers.get('Idempotency-Key')).toBe(sent[0]?.headers.get('Idempotency-Key'));
  // The photo itself is as it was.
  expect(state.pieces[0]).toEqual(evidence(0));
});

test('a copy that arrived without its marks goes again when the person cancels', async () => {
  const { routes, state } = inspectionServer({ pieces: [evidence(0)] });
  const copy = evidence(1).id;
  const api = apiOf({
    ...routes,
    [`GET /orgs/${NORTH.id}/files/${PHOTO.id}/content`]: () => new Response('photo', { headers: { 'Content-Type': 'image/jpeg' } }),
    [`PUT ${ONE}/evidence/${copy}`]: () => { throw new TypeError('Failed to fetch'); },
  });
  const { user } = await openApp(PAGE, api);
  await user.click(within(await screen.findByRole('group', { name: `File ${PHOTO.name}` })).getByRole('button', { name: 'Draw on the photo' }));
  await user.click(await screen.findByRole('button', { name: 'Arrow' }));
  await user.click(screen.getByRole('button', { name: 'Place in the middle' }));
  await user.click(screen.getByRole('button', { name: 'Save the photo with the marks' }));
  expect(await screen.findByText(/^It is not certain that this was saved/)).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  const asked = within(await screen.findByRole('alertdialog', { name: 'Discard the marks' }));
  await user.click(asked.getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  expect(state.pieces.map(({ removedAt }) => removedAt)).toEqual([null, null]);

  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Discard the marks' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Save the photo with the marks' })).not.toBeInTheDocument());
  expect(state.pieces.map(({ id, removedAt }) => [id, removedAt !== null])).toEqual([[PIECE, false], [copy, true]]);
});

test('a removed file no longer counts, and a file whose check runs offers no drawing', async () => {
  const waiting = evidence(1, { file: { ...PHOTO, name: 'new.jpg', scanState: 'Waiting' } });
  const { routes } = inspectionServer({ pieces: [evidence(0), waiting] });
  const { user } = await openApp(PAGE, apiOf(routes));
  const unchecked = within(await screen.findByRole('group', { name: 'File new.jpg' }));
  expect(unchecked.queryByRole('button', { name: 'Draw on the photo' })).not.toBeInTheDocument();
  const piece = within(screen.getByRole('group', { name: `File ${PHOTO.name}` }));
  expect(piece.getByRole('button', { name: 'Draw on the photo' })).toBeInTheDocument();
  await user.click(piece.getByRole('button', { name: `Delete ${PHOTO.name}` }));
  const dialog = within(await screen.findByRole('alertdialog'));
  await user.click(dialog.getByRole('button', { name: `Delete ${PHOTO.name}` }));
  await waitFor(() => expect(screen.queryByRole('group', { name: `File ${PHOTO.name}` })).not.toBeInTheDocument());
});

test('the position is read only after a press, and is saved with its accuracy', async () => {
  const getCurrentPosition = vi.fn((done: (position: { coords: object }) => void) => {
    done({ coords: { latitude: 41.0082, longitude: 28.9784, accuracy: 12 } });
  });
  giveDevice(getCurrentPosition);
  const api = apiOf(inspectionServer().routes);
  const { user } = await openApp(PAGE, api);
  const place = await question('Where were you?');
  expect(getCurrentPosition).not.toHaveBeenCalled();
  await user.click(place.getByRole('button', { name: 'Take the position' }));
  expect(await place.findByText(/accurate to about 12 m/)).toBeInTheDocument();
  await waitFor(() => expect(api.sent(PLACE)).toEqual([
    { version: 0, answer: { type: 'place', fieldId: POSITION, latitude: 41.0082, longitude: 28.9784, accuracyMeters: 12 } },
  ]));
});

test('whoever does not give the position goes on with a reason', async () => {
  const getCurrentPosition = (_done: unknown, refuse: (error: { code: number }) => void) => { refuse({ code: 1 }); };
  giveDevice(getCurrentPosition);
  const api = apiOf(inspectionServer().routes);
  const { user } = await openApp(PAGE, api);
  const place = await question('Where were you?');
  await user.click(place.getByRole('button', { name: 'Take the position' }));
  expect(await place.findByText(/^The browser does not give the position/)).toBeInTheDocument();
  await user.click(place.getByRole('checkbox', { name: /does not apply here/ }));
  await user.type(await place.findByRole('textbox', { name: /^Reason/ }), 'No signal');
  expect(await place.findByText('Saved')).toBeInTheDocument();
  expect(api.sent(PLACE)).toEqual([{ version: 0, answer: { type: 'notApplicable', fieldId: POSITION, reason: 'No signal' } }]);
});

test('the answer from before comes back when the question applies after all', async () => {
  giveDevice((done: (position: { coords: object }) => void) => done({ coords: { latitude: 41.0082, longitude: 28.9784, accuracy: 12 } }));
  const api = apiOf(inspectionServer().routes);
  const { user } = await openApp(PAGE, api);
  const place = await question('Where were you?');
  await user.click(place.getByRole('button', { name: 'Take the position' }));
  await waitFor(() => expect(api.sent(PLACE)).toHaveLength(1));
  const box = place.getByRole('checkbox', { name: /does not apply here/ });
  await user.click(box);
  await user.type(await place.findByRole('textbox', { name: /^Reason/ }), 'No signal');
  await waitFor(() => expect(api.sent(PLACE)).toHaveLength(2));
  await user.click(box);
  await waitFor(() => expect(api.sent(PLACE)).toHaveLength(3));
  const answers = (api.sent(PLACE) as { answer: unknown }[]).map(({ answer }) => answer);
  expect(answers[2]).toEqual(answers[0]);
});

test('an answer that was saved does not count on while the reason why it does not apply is missing', async () => {
  const given: Answer = { type: 'notApplicable', fieldId: POSITION, reason: 'No signal' };
  const { user } = await openApp(PAGE, apiOf(inspectionServer({ answers: [answered(given)] }).routes));
  const place = await question('Where were you?');
  const handIn = screen.getByRole('button', { name: 'Hand in the inspection' });
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));

  await user.clear(place.getByRole('textbox', { name: /^Reason/ }));
  // The field stays, so that another reason can be written.
  expect(place.getByRole('textbox', { name: /^Reason/ })).toHaveValue('');
  expect(place.getByRole('checkbox', { name: /does not apply here/ })).toBeChecked();
  await waitFor(() => expect(handIn).toHaveAttribute('aria-disabled', 'true'));
  await user.type(place.getByRole('textbox', { name: /^Reason/ }), 'Roof of steel');
  expect(await place.findByText('Saved')).toBeInTheDocument();
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a saved position waits with the hand-in from the moment that it is said not to apply', async () => {
  const given: Answer = { type: 'place', fieldId: POSITION, latitude: 41.01, longitude: 29.02, accuracyMeters: 12 };
  const { user } = await openApp(PAGE, apiOf(inspectionServer({ answers: [answered(given)] }).routes));
  const place = await question('Where were you?');
  const handIn = screen.getByRole('button', { name: 'Hand in the inspection' });
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));

  await user.click(place.getByRole('checkbox', { name: /does not apply here/ }));
  await waitFor(() => expect(handIn).toHaveAttribute('aria-disabled', 'true'));
  expect(place.queryByText('Saved')).not.toBeInTheDocument();
  await user.click(place.getByRole('checkbox', { name: /does not apply here/ }));
  await waitFor(() => expect(handIn).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a typed signature sends role, declaration and the version of the answers, and ends when an answer changes', async () => {
  const api = apiOf(inspectionServer({ answers: [answered(DRY)] }).routes);
  const { user } = await openApp(PAGE, api);
  const field = await signing();
  await user.click(field.getByRole('button', { name: 'Type the name' }));
  await user.type(await field.findByRole('textbox', { name: /^Full name/ }), 'Can Demir');
  await user.type(field.getByRole('textbox', { name: /^Your role/ }), 'Technician');
  await user.click(field.getByRole('button', { name: 'Sign' }));
  expect(await field.findByText('Valid for the present answers')).toBeInTheDocument();
  expect(field.getByText('The name was typed, not drawn.')).toBeInTheDocument();
  expect(field.getByText('This is not a qualified electronic signature.')).toBeInTheDocument();
  expect(new URLSearchParams(api.asked(UPLOAD)[0]).get('field')).toBe(SIGNED);
  expect(api.sent(SIGN)).toEqual([{
    answersVersion: 1, role: 'Technician', declaration: 'I confirm that the answers and files of the inspection “Pump round” are correct.',
  }]);

  await user.click((await question('1.1 Does the pump leak?')).getByRole('radio', { name: 'Yes' }));
  expect(await field.findByText('No longer valid, because an answer changed')).toBeInTheDocument();
  // The old one stays, and there is room for a new one.
  expect(field.getByRole('group', { name: 'Signature: Technician' })).toBeInTheDocument();
  expect(field.getByRole('button', { name: 'Sign' })).toBeInTheDocument();
});

test('nobody signs while an answer is not saved, or without having seen the answers of now', async () => {
  const { routes, answerElsewhere } = inspectionServer({ answers: [answered(DRY)] });
  const answer = `PUT ${ONE}/answers/${LEAKS}`;
  const api = apiOf({ ...routes, [answer]: () => { throw new TypeError('Failed to fetch'); } });
  const { user } = await openApp(PAGE, api);
  const field = await signing();
  await user.click(field.getByRole('button', { name: 'Type the name' }));
  await user.type(await field.findByRole('textbox', { name: /^Full name/ }), 'Can Demir');
  await user.type(field.getByRole('textbox', { name: /^Your role/ }), 'Technician');
  const leaks = await question('1.1 Does the pump leak?');
  await user.click(leaks.getByRole('radio', { name: 'Yes' }));
  expect(await field.findByText('You can sign when all answers are saved.')).toBeInTheDocument();
  expect(field.getByRole('button', { name: 'Sign' })).toHaveAttribute('aria-disabled', 'true');
  await user.click(await leaks.findByRole('button', { name: 'Discard my answer' }));
  const discarding = within(await screen.findByRole('alertdialog', { name: 'Discard my answer' }));
  expect(discarding.getByText('“Yes” is not saved and will be lost.')).toBeInTheDocument();
  await user.click(discarding.getByRole('button', { name: 'Discard my answer' }));

  answerElsewhere(LEAKING);
  await user.click(field.getByRole('button', { name: 'Sign' }));
  expect(await field.findByText(/^An answer has changed in the meantime/)).toBeInTheDocument();
  expect(field.queryByText('Valid for the present answers')).not.toBeInTheDocument();
});

test('an ended signature stays visible beside the valid one', async () => {
  const { routes } = inspectionServer({ pieces: [
    evidence(0, { fieldId: SIGNED, signature: { ...signature(false), role: 'Trainee' } }),
    evidence(1, { fieldId: SIGNED, signature: signature(true) }),
  ] });
  await openApp(PAGE, apiOf(routes));
  const field = await signing();
  expect(within(field.getByRole('group', { name: 'Signature: Trainee' })).getByText('No longer valid, because an answer changed')).toBeInTheDocument();
  expect(within(field.getByRole('group', { name: 'Signature: Technician' })).getByText('Valid for the present answers')).toBeInTheDocument();
  expect(field.queryByRole('button', { name: 'Sign' })).not.toBeInTheDocument();
});
