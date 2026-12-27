import { RECIPIENTS } from '../sla/escalations';
import { readTarget, targetValues } from '../sla/handoverValues';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { WORK_STATUSES } from '../workOrders/workOrders';
import { ACTIONS, TRIGGERS, type RuleDefinition } from './workflows';

/** The fields of the form that say who gets the work. */
export const TARGET_FIELDS = { kind: 'targetKind', team: 'team', person: 'person' } as const;
export const YES = 'yes';
export const NO = 'no';
/** The error of the server that means the choice of the people who are told. */
export const RECIPIENT_FIELD = 'recipients';

const LONGEST_DAYS = 365;
const DAYS = /^\d{1,3}$/;

const originOf = (isRequest: boolean | null | undefined) => (typeof isRequest === 'boolean' && (isRequest ? YES : NO)) || '';

export function ruleValues(name: string, definition: RuleDefinition | null): Record<string, string> {
  const { condition, action } = definition ?? {};
  const followUp = action?.followUp;
  return {
    name,
    trigger: definition?.trigger ?? 'WorkCreated',
    facilityId: condition?.facilityId ?? '',
    workTypeId: condition?.workTypeId ?? '',
    categoryId: condition?.categoryId ?? '',
    priority: condition?.priority ?? '',
    status: condition?.status ?? '',
    origin: originOf(condition?.isRequest),
    action: action?.kind ?? 'Assign',
    ...targetValues(TARGET_FIELDS, action?.target ?? followUp?.target),
    ...Object.fromEntries(RECIPIENTS.map((recipient) => [recipient, action?.recipients?.includes(recipient) ? YES : ''])),
    title: followUp?.title ?? '',
    description: followUp?.description ?? '',
    newWorkTypeId: followUp?.workTypeId ?? '',
    newPriority: followUp?.priority ?? 'None',
    days: typeof followUp?.dueInDays === 'number' ? String(followUp.dueInDays) : '',
  };
}

/** The name in the answer of the server for each field that has another one in the form. */
export const serverNames = {
  // A team or a person that does not fit is refused with the whole action.
  targetKind: 'definition.action',
  trigger: 'definition.trigger',
  facilityId: 'definition.condition.facilityId',
  workTypeId: 'definition.condition.workTypeId',
  categoryId: 'definition.condition.categoryId',
  priority: 'definition.condition.priority',
  status: 'definition.condition.status',
  title: 'definition.action.followUp.title',
  description: 'definition.action.followUp.description',
  newWorkTypeId: 'definition.action.followUp.workTypeId',
  newPriority: 'definition.action.followUp.priority',
  days: 'definition.action.followUp.dueInDays',
} as const;

/** What the form says, with the fields that are still wrong by the names of the server. */
export function readRule(values: Record<string, string>): { definition: RuleDefinition; wrong: Record<string, string[]> } {
  const text = (name: string) => values[name]?.trim() ?? '';
  const idOf = (name: string) => values[name] || null;
  const kind = ACTIONS.find((one) => one === values.action) ?? 'Assign';
  const trigger = TRIGGERS.find((one) => one === values.trigger) ?? 'WorkCreated';
  const { target, missing } = readTarget(TARGET_FIELDS, values);
  const recipients = RECIPIENTS.filter((recipient) => values[recipient] === YES);
  const days = text('days');
  const areDaysWrong = days !== '' && !(DAYS.test(days) && Number(days) <= LONGEST_DAYS);
  const wrong = {
    ...(kind !== 'Notify' && missing && { [missing]: ['required'] }),
    ...(kind === 'Assign' && !missing && !target && { [serverNames.targetKind]: ['required'] }),
    ...(kind === 'Notify' && recipients.length === 0 && { [RECIPIENT_FIELD]: ['required'] }),
    ...(kind === 'FollowUp' && areDaysWrong && { [serverNames.days]: ['number'] }),
  };
  return {
    wrong,
    definition: {
      trigger,
      condition: {
        facilityId: idOf('facilityId'),
        workTypeId: idOf('workTypeId'),
        categoryId: idOf('categoryId'),
        priority: PRIORITIES.find((one) => one === values.priority) ?? null,
        // Only a change has a new state.
        status: trigger === 'StatusChanged' ? WORK_STATUSES.find((one) => one === values.status) ?? null : null,
        isRequest: values.origin ? values.origin === YES : null,
      },
      action: {
        kind,
        target: kind === 'Assign' ? target : null,
        recipients: kind === 'Notify' ? recipients : null,
        followUp: kind === 'FollowUp' ? {
          title: text('title'),
          description: text('description'),
          workTypeId: values.newWorkTypeId ?? '',
          priority: PRIORITIES.find((one) => one === values.newPriority) ?? 'None',
          dueInDays: days === '' || areDaysWrong ? null : Number(days),
          target,
        } : null,
      },
    },
  };
}
