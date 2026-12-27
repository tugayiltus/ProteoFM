import { randomUUID } from 'node:crypto';
import { expect, type Browser, type Page } from '@playwright/test';
import { CHECKED, picture, sessionFile, test } from './installation';
import { choose, join, made } from './people';

const PLANNED = 'Check the lift';
const REQUESTED = 'Drum does not turn';
const SEAL = 'Is the seal dry?';
const CLEAN = 'Is it clean?';
const [BEFORE, AFTER] = ['Before the work', 'After the work'];
const MILLISECONDS_OF_A_DAY = 86_400_000;
// The worker looks for due plans every fifteen seconds.
const PLANNED_SOON = { timeout: 45_000 };

interface Row { id: string; version: number }
interface Rows<T> { items: T[] }
interface Finding { version: number; item: { state: string; correctiveWork: { details: { workOrderId: string } | null } | null } }

/** The day in UTC, so many days from now. */
const dayAfter = (days: number) => new Date(Date.now() + days * MILLISECONDS_OF_A_DAY).toISOString().slice(0, 10);

/** What the plan and both programs say about their days. None of it falls on today. */
const recurring = {
  every: 1, startsOn: dayAfter(2), endsOn: null, timeZone: 'UTC', months: [], skippedDays: [], teamId: null,
};

/** The administrator prepares a site with a lift and a laundry, a team and four invitations. */
async function prepare(browser: Browser, organization: string) {
  const context = await browser.newContext({ storageState: sessionFile(organization) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}`;
  const read = async <T>(address: string) => await (await request.get(`${base}/${address}`)).json() as T;
  const add = <T = Row>(address: string, data: unknown) => made<T>(request, 'POST', `${base}/${address}`, data);
  const put = (address: string, data: unknown) => made(request, 'PUT', `${base}/${address}`, data);

  const facility = await add('locations', { kind: 'Facility', parentId: null, code: 'QUAY', name: 'Quay', timeZone: 'Europe/Istanbul' });
  const zone = await add('locations', { kind: 'Building', parentId: facility.id, code: 'WING', name: 'North wing' });
  const place = await add('locations', { kind: 'Area', parentId: zone.id, code: 'LAUNDRY', name: 'Laundry' });
  const { code } = await add<{ code: string }>(`locations/${place.id}/labels`, {});
  const kind = await add('asset-categories', { code: 'LIFT', name: 'Lifts' });
  const lift = await add('assets', { code: 'L-1', name: 'Lift', categoryId: kind.id, facilityId: facility.id, criticality: 'Low' });
  const category = await add('request-categories', { name: 'Machines', priority: 'High' });
  const team = await add('teams', { facilityId: facility.id, name: 'Day shift' });
  const roles = { rita: 'Requester', theo: 'Technician', cleo: 'Technician', sven: 'FacilityAdmin' };
  for (const [name, role] of Object.entries(roles)) {
    await add('invitations', { email: `${name}@${organization}.test`, grants: [{ role, facilityId: facility.id }] });
  }

  const memberOf = async (name: string) => {
    const { items: [member] } = await read<Rows<{ id: string }>>(`members?search=${name}@${organization}.test`);
    return member?.id ?? '';
  };
  const publishProcedure = async (procedureCode: string, title: string, fields: unknown[]) => {
    const { id: procedure, version } = await add('procedures', { code: procedureCode, title });
    await put(`procedures/${procedure}/draft`, { version, definition: { sections: [{ id: randomUUID(), title: 'Work', fields }] } });
    await add(`procedures/${procedure}/publish`, { version: (await read<Row>(`procedures/${procedure}`)).version });
    return procedure;
  };

  /** Planned work starts after the lockout was read and ends with a measurement. Every fault makes work by itself. */
  const makeRules = async () => {
    const { items: [preventive] } = await read<Rows<Row>>('work-types?key=preventive');
    const rules = `work-types/${preventive?.id ?? ''}/field-rules`;
    await put(`${rules}/draft`, {
      version: (await read<Row>(rules)).version,
      conditions: [
        { id: randomUUID(), stage: 'Start', kind: 'DocumentRead', subject: 'Lockout of the lift' },
        { id: randomUUID(), stage: 'HandIn', kind: 'FinalMeasurement', subject: 'Lift', quantity: 'Pressure', unit: 'Bar', least: 1, most: 6 },
      ],
    });
    await add(`${rules}/publish`, { version: (await read<Row>(rules)).version });
    await put('finding-rule', { version: 0, automaticWork: 'EveryFailure' });
    return preventive?.id ?? '';
  };

  /** The plan warns two days early. So its work is due the day after tomorrow and is made now, without moving a clock. */
  const makePlan = async (assigneeId: string) => {
    const plan = await add('maintenance-plans', {
      assetId: lift.id,
      terms: {
        ...recurring, title: PLANNED, description: 'Look at the ropes.', workTypeId: await makeRules(), categoryId: category.id,
        priority: 'High', estimateMinutes: 45, assigneeId, departmentId: null, unit: 'Week', localMinute: 0, warningDays: 2, procedureId: null,
      },
    });
    await add(`maintenance-plans/${plan.id}/publish`, {
      version: (await read<Row>(`maintenance-plans/${plan.id}`)).version, reason: null,
    });
    return plan.id;
  };

  const makePrograms = async (assigneeId: string) => {
    const terms = (name: string, checkpoint: object) => ({
      ...recurring, name, unit: 'Day', localMinute: 360, windowMinutes: 60, isActive: true, checkpoints: [{ ...checkpoint, assigneeId }],
    });
    const seal = await publishProcedure('SEAL', 'Look at the seal', [
      { type: 'yesNo', id: randomUUID(), phase: 'Work', label: SEAL, isRequired: true, weight: 1, isCritical: true },
    ]);
    const photo = (label: string, phase: string) => ({
      type: 'photo', id: randomUUID(), phase, label, isRequired: true, contentTypes: ['image/png'], largestBytes: 5_000_000,
    });
    const clean = await publishProcedure('CLEAN', 'Clean the place', [
      { type: 'yesNo', id: randomUUID(), phase: 'Work', label: CLEAN, isRequired: true }, photo(BEFORE, 'Start'), photo(AFTER, 'HandOver'),
    ]);
    const inspection = await add('inspection-programs', {
      facilityId: facility.id, terms: terms('Round of the lift', { assetId: lift.id, procedureId: seal }),
    });
    const cleaning = await add('cleaning/programs', {
      facilityId: facility.id, terms: terms('Cleaning of the wing', { locationId: place.id, procedureId: clean }),
      cleaning: { zoneId: zone.id, shift: 'Early', products: ['Neutral cleaner'], equipment: ['Mop'] },
    });
    return { inspection: inspection.id, cleaning: cleaning.id };
  };

  /** Everything that names a person waits until the people have joined. */
  const finish = async () => {
    const [theo, cleo] = [await memberOf('theo'), await memberOf('cleo')];
    await put(`teams/${team.id}/members`, { version: team.version, memberIds: [theo] });
    const [plan, programs] = [await makePlan(theo), await makePrograms(cleo)];
    await context.close();
    return { base, code, theo, plan, programs };
  };
  return finish;
}

type Day = Awaited<ReturnType<Awaited<ReturnType<typeof prepare>>>>;

const read = async <T>(page: Page, day: Day, address: string) =>
  await (await page.request.get(`${day.base}/${address}`)).json() as T;

/** The worker writes notifications a moment after the change. */
const expectNotified = (page: Page, text: string) => expect(async () => {
  await page.goto('/notifications');
  await expect(page.getByText(text).first()).toBeVisible({ timeout: 2_000 });
}).toPass({ timeout: 30_000 });

async function submit(page: Page, solution: string) {
  await page.getByRole('button', { name: 'Submit for review' }).click();
  const dialog = page.getByRole('dialog', { name: 'Submit for review' });
  await dialog.getByRole('textbox', { name: /^What was done\?/ }).fill(solution);
  await dialog.getByRole('button', { name: 'Submit for review' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText('The work waits for a review.')).toBeVisible();
}

async function closeWork(page: Page, work: string) {
  await page.goto(`/work-orders/${work}`);
  await page.getByRole('button', { name: 'Close the work' }).click();
  await expect(page.getByRole('button', { name: 'Reopen the work' })).toBeVisible();
}

/** Work without conditions: started, handed in, and closed by somebody else. */
async function finishWork(technician: Page, supervisor: Page, work: string, solution: string) {
  await technician.goto(`/field/my-jobs/${work}`);
  await technician.getByRole('button', { name: 'Start the work' }).click();
  await submit(technician, solution);
  await closeWork(supervisor, work);
}

/** The work of a finding is done, the technician records the correction, and the supervisor verifies it. */
async function correct(technician: Page, supervisor: Page, day: Day, finding: string) {
  const { version, item: { correctiveWork } } = await read<Finding>(supervisor, day, `findings/${finding}`);
  const work = correctiveWork?.details?.workOrderId ?? '';
  await made(supervisor.request, 'POST', `${day.base}/findings/${finding}/assign`, {
    version, severity: 'Critical', responsibleId: day.theo, dueAt: new Date(Date.now() + MILLISECONDS_OF_A_DAY).toISOString(),
  });
  await made(supervisor.request, 'PUT', `${day.base}/work-orders/${work}/assignment`, {
    version: (await read<Row>(supervisor, day, `work-orders/${work}`)).version, assigneeId: day.theo, teamId: null,
  });
  await finishWork(technician, supervisor, work, 'Put in order');

  await technician.goto(`/findings/${finding}`);
  await technician.getByRole('button', { name: 'Record the correction' }).click();
  const correction = technician.getByRole('dialog', { name: 'Record the correction' });
  await correction.getByRole('textbox', { name: /^Cause/ }).fill('Worn out');
  await correction.getByRole('textbox', { name: /^What was done/ }).fill('Put in order');
  await correction.getByRole('button', { name: 'Hand over for verification' }).click();
  await expect(correction).toBeHidden();
  await expect(technician.getByText('Waits for verification').first()).toBeVisible();
  await expect(technician.getByRole('button', { name: 'Verify the correction' })).toHaveCount(0);

  await supervisor.goto(`/findings/${finding}`);
  await supervisor.getByRole('button', { name: 'Verify the correction' }).click();
  const verification = supervisor.getByRole('dialog', { name: 'Verify the correction' });
  await verification.getByRole('radio', { name: 'Enough', exact: true }).check();
  await verification.getByRole('textbox', { name: /^Reason/ }).fill('Looked at it');
  await verification.getByRole('button', { name: 'Save the decision' }).click();
  await expect(verification).toBeHidden();
  await expect.poll(async () => (await read<Finding>(supervisor, day, `findings/${finding}`)).item.state).toBe('Closed');
  return work;
}

async function answer(page: Page, question: string, value: 'Yes' | 'No') {
  await page.getByRole('group', { name: question, exact: true }).getByRole('radio', { name: value, exact: true }).check();
}

/** Hands the inspection of this page in and gives its id. */
async function handIn(page: Page) {
  await page.getByRole('button', { name: 'Hand in the inspection' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Hand in the inspection' }).click();
  await expect(page.getByText('Handed in', { exact: true }).first()).toBeVisible();
  return page.url().split('/').pop() ?? '';
}

/** The code of the label opens the place. The photos before and after the work are the proof. */
async function clean(page: Page, day: Day, round: string, value: 'Yes' | 'No') {
  await page.goto(`/cleaning/rounds/${round}`);
  await expect(page.getByText('0 of 1 places cleaned')).toBeVisible();
  await page.getByRole('textbox', { name: /^Code of the label/ }).fill(day.code);
  await page.getByRole('button', { name: 'Begin with this code' }).click();
  await expect(page).toHaveURL(/\/inspections\/[0-9a-f-]{36}$/);
  for (const [question, name] of [[BEFORE, 'before.png'], [AFTER, 'after.png']] as const) {
    const group = page.getByRole('group', { name: question, exact: true });
    await group.locator('input[type=file]').setInputFiles({ name, mimeType: 'image/png', buffer: picture() });
    await expect(group.getByRole('link', { name })).toBeVisible(CHECKED);
  }

  await answer(page, CLEAN, value);
  return handIn(page);
}

/** Opens what the inspection has found and gives the id of the finding. */
async function findingOf(page: Page, inspection: string, title: string) {
  await page.goto(`/inspections/${inspection}`);
  await page.getByRole('link', { name: title }).first().click();
  await expect(page).toHaveURL(/\/findings\/[0-9a-f-]{36}$/);
  return page.url().split('/').pop() ?? '';
}

async function doPlannedWork(theo: Page, sven: Page, day: Day) {
  const calendar = `from=${dayAfter(0)}&to=${dayAfter(3)}`;
  let work = '';
  await expect(async () => {
    const { items } = await read<Rows<{ workOrderId: string | null }>>(sven, day, `maintenance-occurrences?${calendar}&planId=${day.plan}`);
    work = items[0]?.workOrderId ?? '';
    expect(work).not.toBe('');
  }).toPass(PLANNED_SOON);

  await theo.goto(`/field/my-jobs/${work}`);
  await expect(theo.getByRole('heading', { level: 1, name: PLANNED })).toBeVisible();
  const document = theo.getByRole('group', { name: 'Document read' });
  await document.getByRole('button', { name: 'I have read it' }).click();
  await expect(document.getByText('Fulfilled')).toBeVisible();
  await theo.getByRole('button', { name: 'Start the work' }).click();
  const measurement = theo.getByRole('group', { name: 'Final measurement' });
  await measurement.getByRole('button', { name: 'Enter the measurement' }).click();
  const dialog = theo.getByRole('dialog', { name: 'Enter the measurement' });
  await dialog.getByRole('spinbutton', { name: /^Pressure/ }).fill('4');
  await dialog.getByRole('combobox', { name: /^Unit on the instrument/ }).click();
  await theo.getByRole('option', { name: 'bar', exact: true }).click();
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(measurement.getByText('Fulfilled')).toBeVisible();
  await submit(theo, 'The ropes are in order');

  await expectNotified(sven, 'Work waits for your review');
  await closeWork(sven, work);
  await sven.goto(`/maintenance/calendar?view=list&${calendar}`);
  await expect(sven.getByRole('row', { name: new RegExp(PLANNED) })).toContainText('Done');
  return work;
}

async function handleRequest(rita: Page, theo: Page, sven: Page) {
  await rita.goto('/portal/requests/new');
  await choose(rita, /^Place/, 'Laundry');
  await choose(rita, /^Category/, 'Machines');
  await rita.getByRole('textbox', { name: /^Subject/ }).fill(REQUESTED);
  await rita.getByRole('textbox', { name: /^Description/ }).fill('The drum of the washing machine stands still.');
  await rita.getByRole('button', { name: 'Send the request' }).click();
  await expect(rita).toHaveURL(/\/portal\/requests\/[0-9a-f-]{36}$/);
  const work = rita.url().split('/').pop() ?? '';

  await sven.goto('/operations/approvals');
  await sven.getByRole('button', { name: `Decide on ${REQUESTED}` }).click();
  const dialog = sven.getByRole('dialog', { name: REQUESTED });
  await choose(sven, /^Team/, 'Day shift');
  await dialog.getByRole('button', { name: 'Approve' }).click();
  await expect(dialog).toBeHidden();
  await expectNotified(rita, 'Your request was approved');

  await theo.goto(`/work-orders/${work}`);
  await theo.getByRole('button', { name: 'Take this work' }).click();
  await expect(theo.getByRole('button', { name: 'Take this work' })).toBeHidden();
  await finishWork(theo, sven, work, 'New belt');
  return work;
}

async function inspect(cleo: Page, theo: Page, sven: Page, day: Day) {
  const { id: round } = await made<Row>(cleo.request, 'POST', `${day.base}/inspection-programs/${day.programs.inspection}/rounds`, {});
  await cleo.goto(`/inspection-rounds/${round}`);
  await expect(cleo.getByText('0 of 1 settled')).toBeVisible();
  await cleo.getByRole('button', { name: 'Begin the inspection here' }).click();
  await expect(cleo).toHaveURL(/\/inspections\/[0-9a-f-]{36}$/);
  await answer(cleo, SEAL, 'No');
  const inspection = await handIn(cleo);
  await cleo.goto(`/inspection-rounds/${round}`);
  await expect(cleo.getByText('1 of 1 settled')).toBeVisible();
  return correct(theo, sven, day, await findingOf(sven, inspection, SEAL));
}

async function cleanTwice(cleo: Page, theo: Page, sven: Page, day: Day) {
  const { id: round } = await made<Row>(cleo.request, 'POST', `${day.base}/cleaning/programs/${day.programs.cleaning}/rounds`, {});
  const inspection = await clean(cleo, day, round, 'No');

  await sven.goto(`/cleaning/rounds/${round}`);
  await expect(sven.getByText('Waits for the check')).toBeVisible();
  await expect(sven.getByRole('link', { name: /^Follow-up work: / })).toHaveCount(1);
  await sven.getByRole('button', { name: 'Check the round' }).click();
  const check = sven.getByRole('dialog', { name: 'Check by a supervisor' });
  await check.getByRole('radio', { name: /^Clean again/ }).check();
  await check.getByRole('checkbox', { name: /^1\. / }).check();
  await check.getByRole('textbox', { name: /^Reason/ }).fill('There are stains on the floor');
  await check.getByRole('button', { name: 'Save' }).click();
  await expect(check).toBeHidden();
  await expect(sven.getByText('To be cleaned again')).toBeVisible();
  await sven.getByRole('link', { name: 'Round for the places to clean again' }).click();
  await expect(sven.getByRole('link', { name: 'The round before' })).toBeVisible();
  const again = sven.url().split('/').pop() ?? '';

  await clean(cleo, day, again, 'Yes');
  await sven.reload();
  await sven.getByRole('button', { name: 'Check the round' }).click();
  await check.getByRole('radio', { name: /^Accepted/ }).check();
  await check.getByRole('button', { name: 'Save' }).click();
  await expect(check).toBeHidden();
  await expect(sven.getByText('Accepted', { exact: true }).first()).toBeVisible();
  return correct(theo, sven, day, await findingOf(sven, inspection, CLEAN));
}

test('a day of planned work, a request, an inspection and a cleaning round ends with nothing open', async ({ browser, page: rita }, { project }) => {
  test.slow();
  const organization = project.name;
  const finish = await prepare(browser, organization);
  const another = async () => (await browser.newContext()).newPage();
  const [theo, cleo, sven] = [await another(), await another(), await another()];
  await join(rita, `rita@${organization}.test`, 'Rita');
  await join(theo, `theo@${organization}.test`, 'Theo');
  await join(cleo, `cleo@${organization}.test`, 'Cleo');
  await join(sven, `sven@${organization}.test`, 'Sven');
  const day = await finish();

  const works = [
    await doPlannedWork(theo, sven, day),
    await handleRequest(rita, theo, sven),
    await inspect(cleo, theo, sven, day),
    await cleanTwice(cleo, theo, sven, day),
  ];
  await expectNotified(theo, 'A correction was assigned to you');

  // Sven sees only this site. Each part has left one piece of work, and none is counted twice.
  expect(await read(sven, day, 'work-orders/summary')).toMatchObject({ open: 0, unassigned: 0, waitingForApproval: 0, completed: works.length });
  const { items } = await read<Rows<{ id: string; status: string }>>(sven, day, 'work-orders');
  expect(items.map(({ id }) => id).sort()).toEqual([...works].sort());
  expect(new Set(items.map(({ status }) => status))).toEqual(new Set(['Closed']));
  const findings = await read<Rows<{ state: string }>>(sven, day, 'findings');
  expect(findings.items.map(({ state }) => state)).toEqual(['Closed', 'Closed']);
  for (const person of [theo, cleo, sven]) await person.context().close();
});
