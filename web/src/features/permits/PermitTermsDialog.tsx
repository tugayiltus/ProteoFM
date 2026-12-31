import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { numberInput, refused, useWrongEntries } from '../maintenance/schedule';
import { useAllSkills } from '../workforce/workforce';
import { usePermitTypeSteps, type PermitTypeDetails } from './permitTypes';

const listOf = (text: string) => text.split(' ').filter(Boolean);
/** One line of the text is one point of the list. The same line twice says nothing more. */
const linesOf = (text: string) => [...new Set(text.split('\n').map((line) => line.trim()).filter(Boolean))];

/** Writes the next version. It counts for nobody before somebody publishes it. */
export function PermitTermsDialog({ type, onSaved, onClose }: { type: PermitTypeDetails; onSaved: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const [{ item, draft }] = useState(type);
  const { saveDraft, refresh } = usePermitTypeSteps();
  const skills = useAllSkills();
  const entries = useWrongEntries();
  const form = useForm({
    initial: {
      risks: draft.risks.join('\n'), preconditions: draft.preconditions.join('\n'), measures: draft.measures.join('\n'),
      longestHours: String(draft.longestHours), skillIds: draft.skillIds.join(' '),
    },
    required: ['longestHours'],
    submit: async ({ risks, preconditions, measures, longestHours, skillIds }) => {
      if (entries.names().length > 0) {
        throw refused({ longestHours: ['invalid'] });
      }

      await saveDraft(item.id, {
        version: item.version,
        terms: {
          risks: linesOf(risks), preconditions: linesOf(preconditions), measures: linesOf(measures),
          longestHours: Number(longestHours), skillIds: listOf(skillIds),
        },
      });
      onSaved();
    },
  });
  const chosen = form.field('skillIds');
  const offered = (skills.data ?? []).filter(({ id, isActive }) => isActive || listOf(chosen.value).includes(id));
  return (
    <EditDialog
      title={t('permitTypes.write')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={skills.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {(['risks', 'preconditions', 'measures'] as const).map((name) => (
            <TextArea key={name} {...form.field(name)} label={t(`permits.${name}`)} description={t('permitTypes.lines')} />
          ))}
          <NumberInput
            {...numberInput({ field: form.field, set: form.set, watch: entries.watch, name: 'longestHours' })}
            label={t('permitTypes.longestHours')}
            units={t('permitTypes.hours')}
          />
          {offered.length > 0 && (
            <CheckboxList
              label={t('permits.skills')}
              description={t('permitTypes.skillsHelp')}
              value={listOf(chosen.value)}
              onChange={(ids) => chosen.onChange(ids.join(' '))}
              {...(chosen.status && { status: chosen.status })}
            >
              {offered.map(({ id, name }) => <CheckboxListItem key={id} value={id} label={name} />)}
            </CheckboxList>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
