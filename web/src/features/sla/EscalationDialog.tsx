import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm, type Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { HandoverChoice } from './Handover';
import { readPercent, RECIPIENTS, useRefreshRuleSets, type EscalationRuleSetItem } from './escalations';
import { handoverValues, readHandover } from './handoverValues';
import { useRecipientName } from './useRecipientName';

const INVALID = 400;
const YES = 'yes';
const EVERYWHERE = 'everywhere';
const LEVELS = [1, 2, 3] as const;
const WRONG_LEVELS = 'escalation_rule_set.wrong_levels';

interface Props {
  /** The rules to change, or null for new ones. */
  source: EscalationRuleSetItem | null;
  /** What the rules of the source hold for. */
  name: string;
  /** Whether the organization can still get rules. */
  isEverywhereFree: boolean;
  /** The sites that can still get rules. */
  sites: { value: string; label: string }[];
  onClose: () => void;
}

/** A text that is no number stays with its field, so the number before it must not be saved. */
const UNREAD = '?';
const LEAST_PERCENT = 1;

function PercentInput({ number, form, onUnread }: { number: number; form: Form<string>; onUnread: (isUnread: boolean) => void }) {
  const { t } = useTranslation();
  const { value, ...field } = form.field(`percent${number}`);
  return (
    <NumberInput
      {...field}
      label={t('escalations.level', { number })}
      units="%"
      value={value === '' ? null : Number(value)}
      onChange={(next) => form.set(`percent${number}`, next?.toString() ?? '')}
      onEntryErrorChange={(error) => onUnread(error !== null)}
      min={LEAST_PERCENT}
      isIntegerOnly
      hasClear
    />
  );
}

/** Changes the rules of one scope, or adds them. The scope stays as it was chosen. */
export function EscalationDialog({ source, name, isEverywhereFree, sites, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshRuleSets();
  const recipientName = useRecipientName();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(source);
  const unread = useRef<Partial<Record<number, boolean>>>({});
  const form = useForm<string>({
    initial: {
      facilityId: start?.facilityId ?? (isEverywhereFree || start ? EVERYWHERE : ''),
      ...Object.assign({}, ...LEVELS.map((number) => handoverValues(number, start?.levels[number - 1]?.handover))) as Record<string, string>,
      ...Object.fromEntries(LEVELS.flatMap((number) => {
        const level = start?.levels[number - 1];
        return [
          [`percent${number}`, level ? String(level.percent) : ''],
          ...RECIPIENTS.map((recipient) => [`${recipient}${number}`, level?.recipients.includes(recipient) ? YES : '']),
        ];
      })) as Record<string, string>,
    },
    required: ['facilityId', 'percent1'],
    // The server speaks of all levels together. Its error stands beside the first one.
    serverNames: { percent1: 'levels' },
    submit: async (values) => {
      const rows = LEVELS.map((number) => ({
        number,
        text: unread.current[number] ? UNREAD : (values[`percent${number}`] ?? '').trim(),
        recipients: RECIPIENTS.filter((recipient) => values[`${recipient}${number}`] === YES),
        handover: readHandover(values, number),
      }));
      // A level that is filled in only partly, or that a later one follows, is not left out in silence.
      const last = rows.findLast(({ text, recipients, handover: { target, missing } }) => (
        text !== '' || recipients.length > 0 || target !== null || missing !== null
      ))?.number ?? 0;
      const used = rows.filter(({ number }) => number <= last)
        .map((row) => ({ ...row, percent: readPercent(row.text) }));
      const wrong = used.flatMap(({ number, text, percent, recipients, handover }, index) => {
        const before = used[index - 1]?.percent ?? 0;
        const code = (text === '' && 'required')
          || ((percent === undefined || percent <= before) && WRONG_LEVELS)
          || (recipients.length === 0 && 'escalation_rule_set.no_recipients');
        return [
          ...(code ? [[number === 1 ? 'levels' : `percent${number}`, [code]]] : []),
          ...(handover.missing ? [[handover.missing, ['required']]] : []),
        ];
      });
      if (wrong.length > 0) {
        throw new ApiError(INVALID, 'validation.failed', Object.fromEntries(wrong) as Record<string, string[]>);
      }

      const levels = used.map(({ percent, recipients, handover: { target } }) => (
        { percent: percent ?? 0, recipients, ...(target && { handover: target }) }
      ));
      const facilityId = values.facilityId === EVERYWHERE ? null : values.facilityId ?? null;
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/escalation-rule-sets/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, levels } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/escalation-rule-sets', { params: { path: { orgId } }, body: { facilityId, levels } })));
      await refresh();
      onClose();
    },
  });
  const { facilityId: scope } = form.values;
  return (
    <EditDialog
      title={start ? t('escalations.edit', { name }) : t('escalations.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!start && (
            <Selector
              {...form.field('facilityId')}
              label={t('policies.scope')}
              description={t('escalations.scopeHelp')}
              onChange={(value) => {
                form.set('facilityId', value);
                // A team or a person of another site cannot get the work of this one.
                LEVELS.forEach((number) => Object.keys(handoverValues(number, null)).forEach((name) => form.set(name, '')));
              }}
              options={[...(isEverywhereFree ? [{ value: EVERYWHERE, label: t('policies.everywhere') }] : []), ...sites]}
              hasSearch
            />
          )}
          <Text type="supporting">{t('escalations.levelsHelp')}</Text>
          <Text type="supporting">{t('escalations.handoverHelp')}</Text>
          {LEVELS.map((number) => (
            <VStack key={number} gap={2}>
              <PercentInput
                number={number}
                form={form}
                onUnread={(isUnread) => {
                  unread.current[number] = isUnread;
                }}
              />
              {RECIPIENTS.map((recipient) => (
                <CheckboxInput
                  key={recipient}
                  label={t('escalations.recipientOf', { number, recipient: recipientName(recipient) })}
                  value={form.values[`${recipient}${number}`] === YES}
                  onChange={(value) => form.set(`${recipient}${number}`, value ? YES : '')}
                />
              ))}
              <HandoverChoice number={number} form={form} facilityId={scope && scope !== EVERYWHERE ? scope : null} />
            </VStack>
          ))}
        </VStack>
      </form>
    </EditDialog>
  );
}
