// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { FAILED, inspectionServer, OPEN } from '../../../test/inspections';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import {
  INSPECTION_RESULT, ONE_LINK, onResults, RESULT, RESULT_ADDRESS, RESULT_CODE, RESULT_LINK, RESULT_LINKS, SHARED_RESULT, WITHDRAWN_LINK,
} from '../../../test/results';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));

const PAGE = `/inspections/${FAILED.id}/result`;
const SHARED = `/guest/results#code=${RESULT_CODE}`;
const OPENED = 'POST /guest/results/open';
const PRINT = 'POST /guest/results/print';
const NOTICE = 'This page shows what was recorded. It does not decide that a product is safe.';

/** A planner of one site. Without the second right a person only reads. */
const server = (rights: ('ViewWorkOrders' | 'ManageWorkOrders')[] = ['ViewWorkOrders', 'ManageWorkOrders']) => onResults(new FakeApi({
  'GET /me': account({ permissions: rights.map((permission) => ({ permission, facilityIds: [SITE.id] })) }),
}));
const guest = () => onResults(new FakeApi());

/** The value that stands beside a label. */
const valueOf = (label: string) => screen.getByText(label, { selector: 'dt, dt *' }).closest('dt')?.nextElementSibling;

test('completion, score and critical failure are three values, and nobody claims that the product is safe', async () => {
  await openApp(PAGE, server());
  await screen.findByRole('heading', { level: 1, name: 'Result: Pump round' });
  await waitFor(() => expect(valueOf('Filled in')).toHaveTextContent('86% · 12 of 14 questions'));
  expect(valueOf('Conformity score')).toHaveTextContent('66.67%');
  expect(valueOf('Critical failure')).toHaveTextContent('A critical item failed');
  expect(screen.getByText(NOTICE)).toBeInTheDocument();
});

test('a complete form with a critical failure still names the failure', async () => {
  const complete = {
    ...INSPECTION_RESULT, conformityScore: 100, summary: { completion: { answered: 14, applicable: 14, percent: 100 }, unanswered: [], notApplicable: [] },
  };
  await openApp(PAGE, server().on({ [`GET ${RESULT}`]: () => complete }));
  await screen.findByText('Every question has an answer.');
  expect(valueOf('Filled in')).toHaveTextContent('100% · 14 of 14 questions');
  expect(valueOf('Critical failure')).toHaveTextContent('A critical item failed');
  expect(screen.queryByRole('heading', { name: 'Questions that do not apply' })).not.toBeInTheDocument();
});

test('optional questions without an answer are listed with the reason and lead to their question', async () => {
  const { user } = await openApp(PAGE, server());
  const gaps = within(await screen.findByRole('list', { name: 'Questions without an answer' }));
  expect(gaps.getByText('Optional · A photo is missing')).toBeInTheDocument();
  expect(gaps.getByText('Optional · Left empty')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'Questions that do not apply' })).getByText('The pump has no filter.')).toBeInTheDocument();

  const question = await screen.findByRole('group', { name: 'Where were you?' });
  await user.click(gaps.getByRole('button', { name: /Where were you\?/ }));
  expect(question).toHaveFocus();
});

test('the page shows the work, the times, the solution and what was corrected', async () => {
  await openApp(PAGE, server());
  expect(await screen.findByText('The seal is new.')).toBeInTheDocument();
  expect(valueOf('Duration')).toHaveTextContent('60 minutes');
  expect(await screen.findByRole('table', { name: 'Findings' })).toHaveTextContent('The guard is loose');
  const measures = within(screen.getByRole('list', { name: 'Corrections' }));
  expect(measures.getByText('What was done: New bolts are in.')).toBeInTheDocument();
  expect(measures.getByText('What was done: It is tight.')).toBeInTheDocument();
});

test('a link is made for one recipient, and its address is shown once without a claim that it was sent', async () => {
  const api = server().on({ [`POST ${RESULT_LINKS}`]: () => Response.json({ link: RESULT_LINK, address: RESULT_ADDRESS }, { status: 201 }) });
  const { user } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Create a link' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Create a link' }));
  await user.click(dialog.getByRole('button', { name: 'Create' }));
  expect(api.sent(`POST ${RESULT_LINKS}`)).toEqual([]);
  expect(dialog.getByRole('textbox', { name: /^Recipient/ })).toBeInvalid();

  await user.type(dialog.getByRole('textbox', { name: /^Recipient/ }), ' Lena Brandt ');
  await user.type(dialog.getByRole('textbox', { name: /^Email address/ }), 'lena@customer.test');
  const days = dialog.getByRole('combobox', { name: /^How long it is valid/ });
  await user.click(days);
  await user.click(listOf(days).getByRole('option', { name: '30 days', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Create' }));

  expect(await screen.findByDisplayValue(RESULT_ADDRESS)).toBeInTheDocument();
  expect(screen.getByText('Send this address to the recipient yourself. It is shown only now.')).toBeInTheDocument();
  expect(screen.queryByRole('img', { name: 'QR code of the link' })).not.toBeInTheDocument();
  expect(api.sent(`POST ${RESULT_LINKS}`)).toEqual([{ recipientName: 'Lena Brandt', recipientEmail: 'lena@customer.test', validDays: 30 }]);
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
});

test('the openings of a link are listed, and a link is withdrawn after a question', async () => {
  let link = RESULT_LINK;
  const withdraw = `POST ${ONE_LINK}/${RESULT_LINK.id}/revoke`;
  const api = server().on({
    [`GET ${RESULT_LINKS}`]: () => ({ items: [link, WITHDRAWN_LINK], total: 2 }),
    [withdraw]: () => (link = { ...link, status: 'Revoked', version: 5 }),
  });
  const { user } = await openApp(PAGE, api);
  expect((await rowOf('Lena Brandt')).getByText('Active')).toBeInTheDocument();

  await chooseAction(user, 'Lena Brandt', 'Show openings');
  const openings = within(await screen.findByRole('list', { name: 'Openings by Lena Brandt' }));
  expect(openings.getByText('Taken as a PDF')).toBeInTheDocument();
  expect(openings.getByText('Read')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Openings by Lena Brandt' })).toHaveFocus());

  await chooseAction(user, 'Lena Brandt', 'Withdraw');
  const question = within(await screen.findByRole('alertdialog', { name: 'Withdraw' }));
  expect(question.getByText('Lena Brandt can no longer open this result.')).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Withdraw' }));
  await waitFor(async () => expect((await rowOf('Lena Brandt')).getByText('Withdrawn')).toBeInTheDocument());
  expect(api.sent(withdraw)).toEqual([{ version: 4 }]);
});

test('whoever only reads sees no links, and an open inspection has no way to its result', async () => {
  const reader = server(['ViewWorkOrders']);
  const { unmount } = await openApp(PAGE, reader);
  await screen.findByRole('list', { name: 'Questions without an answer' });
  expect(screen.queryByRole('heading', { name: 'Links for recipients' })).not.toBeInTheDocument();
  expect(reader.asked(`GET ${RESULT_LINKS}`)).toEqual([]);
  unmount();

  const { unmount: leave } = await openApp(`/inspections/${FAILED.id}`, server());
  expect(await screen.findByRole('link', { name: 'Result' })).toHaveAttribute('href', PAGE);
  leave();
  await openApp(`/inspections/${OPEN.id}`, server().on(inspectionServer().routes));
  await screen.findByRole('heading', { level: 1, name: 'Pump round' });
  expect(screen.queryByRole('link', { name: 'Result' })).not.toBeInTheDocument();
});

test('a recipient reads the result without an account, and the link is opened once', async () => {
  const api = guest();
  await openApp(SHARED, api);
  await screen.findByRole('heading', { level: 1, name: 'Result: Pump round' });
  expect(valueOf('Filled in')).toHaveTextContent('86% · 12 of 14 questions');
  expect(valueOf('Critical failure')).toHaveTextContent('A critical item failed');
  expect(screen.getByText(NOTICE)).toBeInTheDocument();
  expect(valueOf('Organization')).toHaveTextContent('North');
  expect(within(screen.getByRole('group', { name: 'Where does it leak?' })).getByText('At the seal')).toBeInTheDocument();
  expect(within(screen.getByRole('group', { name: 'Signature of the technician' })).getByText(/^Signed as Technician/)).toBeInTheDocument();
  // A question that was never shown is not named.
  expect(screen.queryByRole('group', { name: 'The room is clean' })).not.toBeInTheDocument();
  expect(api.sent(OPENED)).toEqual([{ code: RESULT_CODE }]);
});

test('a withdrawn link shows nothing of the inspection', async () => {
  await openApp(SHARED, guest().on({ [OPENED]: () => problem(400, 'result_link.invalid') }));
  await expectAlert('This link is not valid. Ask the person who sent it for a new one.');
  expect(screen.getByRole('heading', { level: 1, name: 'Result of the inspection' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Download the PDF' })).not.toBeInTheDocument();
});

test('an address without its code asks the server nothing', async () => {
  const api = guest();
  await openApp('/guest/results', api);
  expect(await screen.findByText('This address is not complete. Open the address that you kept.')).toBeInTheDocument();
  expect(api.sent(OPENED)).toEqual([]);
});

test('a recipient takes the PDF in another language', async () => {
  const api = guest().on({ [PRINT]: () => new Response('content', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': 'attachment; filename=result.pdf' },
  }) });
  const { user } = await openApp(SHARED, api);
  const language = await screen.findByRole('combobox', { name: 'Language of the print' });
  await user.click(language);
  await user.click(listOf(language).getByRole('option', { name: 'Deutsch', hidden: true }));
  await user.click(screen.getByRole('button', { name: 'Download the PDF' }));
  expect(await screen.findByText('The file result.pdf was handed to the browser.')).toBeInTheDocument();
  expect(api.sent(PRINT)).toEqual([{ code: RESULT_CODE, language: 'de' }]);
  expect(saveFile).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ size: 'content'.length }), 'result.pdf');
});

test('a form without points and without a question that applies says so', async () => {
  const empty = {
    ...SHARED_RESULT, conformityScore: null, hasCriticalFailure: false,
    summary: { completion: { answered: 0, applicable: 0, percent: null }, unanswered: [], notApplicable: [] },
  };
  await openApp(SHARED, guest().on({ [OPENED]: () => empty }));
  expect(await screen.findByText('No question applies')).toBeInTheDocument();
  expect(valueOf('Critical failure')).toHaveTextContent('No critical item failed');
});
