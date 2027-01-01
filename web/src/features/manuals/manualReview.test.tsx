// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { DRAFT_SOURCES, REVIEWED_SOURCES, SECOND_EDITION, WITHDRAWN_MANUAL } from '../../../test/manuals';
import { openApp } from '../../../test/openApp';
import { account, WHOLE_ORGANIZATION } from '../../../test/people';
import { PROCEDURES, procedureServer, PUMP_ROUND } from '../../../test/procedures';

const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const SOURCES = `GET ${ONE}/manual-sources`;
const REVIEW = `POST ${ONE}/manual-review`;
const PUBLISH = `POST ${ONE}/publish`;
const PAGE = `/procedures/${PUMP_ROUND.id}`;
const HEADING = { level: 2, name: 'Steps of a manual that ended' };

async function openEditor(more: Record<string, Handler | Reply> = {}) {
  const library = procedureServer();
  let sources: Reply = DRAFT_SOURCES;
  const server = new FakeApi({
    'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
    ...library.routes,
    [SOURCES]: () => sources,
    [REVIEW]: () => (sources = REVIEWED_SOURCES),
    ...more,
  });
  const app = await openApp(`${PAGE}/edit`, server);
  await screen.findByRole('list', { name: 'Sections' });
  return { ...app, library, server };
}
const confirm = (user: UserEvent) => user.click(screen.getByRole('button', { name: 'Confirm the review' }));

test('the editor shows what changed and which steps wait, and confirming ends the review', async () => {
  const { user, server } = await openEditor();
  await screen.findByRole('heading', HEADING);

  const replaced = within(screen.getByRole('list', { name: 'Steps from NW 40 service manual (2)' }));
  expect(replaced.getByRole('heading', { name: 'Does the pump leak?' })).toBeInTheDocument();
  expect(replaced.getByText('Edition 2, page 12')).toBeInTheDocument();
  expect(replaced.getByText('Check the oil level every week.')).toBeInTheDocument();
  expect(screen.getByText('Replaced by a newer edition')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'The next edition' })).toHaveAttribute('href', `/manuals/${SECOND_EDITION.replacedById}`);
  expect(screen.getByText(/^Withdrawn: /)).toBeInTheDocument();
  expect(screen.getByText(/The torque values are wrong\./)).toBeInTheDocument();

  await confirm(user);
  expect(await screen.findByText('The review is confirmed. Nothing is published yet.')).toBeInTheDocument();
  expect(server.sent(REVIEW)).toEqual([{
    version: PUMP_ROUND.version,
    manuals: [SECOND_EDITION, WITHDRAWN_MANUAL].map(({ id, version }) => ({ id, version })),
  }]);
  expect(screen.queryByRole('heading', HEADING)).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a waiting step leads to its field, and the field names its source', async () => {
  const { user } = await openEditor();
  await user.click(await screen.findByRole('button', { name: 'Go to the step: Pressure' }));

  await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: /Pressure/ })).toHaveFocus());
  expect(screen.getByText('This step comes from a manual.')).toBeInTheDocument();
  expect(screen.getByText('The manual is not in force any more. This step needs a review.')).toBeInTheDocument();
  expect(screen.getAllByRole('link', { name: 'Valve guide (1)' })).toHaveLength(2);
});

test('a field that nobody copied has no source, and a reviewed one says when', async () => {
  const { user } = await openEditor({ [SOURCES]: REVIEWED_SOURCES });
  const fields = within(screen.getByRole('list', { name: 'Fields of the section' }));
  await user.click(fields.getByRole('button', { name: /^Where does it leak/ }));
  expect(screen.queryByText('This step comes from a manual.')).not.toBeInTheDocument();

  await user.click(fields.getByRole('button', { name: /^Pressure/ }));
  expect(await screen.findByText(/^Reviewed after the manual ended: /)).toBeInTheDocument();
  expect(screen.queryByRole('heading', HEADING)).not.toBeInTheDocument();
});

test('publishing with an open review leads to it', async () => {
  const { user, server } = await openEditor();
  const heading = await screen.findByRole('heading', HEADING);
  await user.click(screen.getByRole('button', { name: 'Publish' }));

  await waitFor(() => expect(heading).toHaveFocus());
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(server.sent(PUBLISH)).toEqual([]);
});

test('a manual that ends while the draft is open refuses the publication and shows the way to the review', async () => {
  let sources: Reply = { version: PUMP_ROUND.version, needsReview: false, manuals: [], steps: [] };
  const { user } = await openEditor({
    [SOURCES]: () => sources,
    [PUBLISH]: () => {
      sources = DRAFT_SOURCES;
      return problem(409, 'procedure.review_needed');
    },
  });
  await user.click(screen.getByRole('button', { name: 'Publish' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));
  await expectAlert('A manual behind this draft is not in force any more. Review its steps first.');

  const heading = await screen.findByRole('heading', HEADING);
  await user.click(screen.getByRole('button', { name: 'Go to the review' }));
  await waitFor(() => expect(heading).toHaveFocus());
});

test('the page of the procedure leads to the review in the editor', async () => {
  const library = procedureServer();
  const { user } = await openApp(PAGE, new FakeApi({
    'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
    ...library.routes,
    [PUBLISH]: () => problem(409, 'procedure.review_needed'),
  }));
  await user.click(await screen.findByRole('button', { name: 'Publish' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Publish' }));

  expect(await screen.findByRole('link', { name: 'Go to the review' })).toHaveAttribute('href', `${PAGE}/edit`);
});

test('a review of an older state reads the draft and the list again', async () => {
  const { user, server, library } = await openEditor({
    [REVIEW]: (body) => ((body as { version: number }).version === library.state.item.version ? REVIEWED_SOURCES : problem(409, 'version.conflict')),
  });
  await screen.findByRole('heading', HEADING);
  const reads = server.asked(SOURCES).length;
  library.saveElsewhere(library.state.definition);
  await confirm(user);

  await expectAlert('The draft or a manual has changed meanwhile, and the list was read again. Look at it once more before you confirm.');
  await waitFor(() => expect(server.asked(SOURCES).length).toBeGreaterThan(reads));
  await waitFor(() => expect(server.asked(`GET ${ONE}/draft`).length).toBeGreaterThan(1));
  await confirm(user);
  await waitFor(() => expect(server.sent(REVIEW)).toMatchObject([{ version: PUMP_ROUND.version }, { version: PUMP_ROUND.version + 1 }]));
});

test('an unsaved draft is saved before its review is confirmed', async () => {
  const { user, server } = await openEditor();
  await screen.findByRole('heading', HEADING);
  await user.type(screen.getByRole('textbox', { name: /^Title of the section/ }), ' today');

  expect(screen.getByText('Save the draft before you confirm the review.')).toBeInTheDocument();
  const button = screen.getByRole('button', { name: 'Confirm the review' });
  expect(button).toHaveAttribute('aria-disabled', 'true');
  await user.click(button);
  expect(server.sent(REVIEW)).toEqual([]);
});
