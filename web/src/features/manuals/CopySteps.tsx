import { Button } from '@astryxdesign/core/Button';
import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { Heading } from '@astryxdesign/core/Heading';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useCallback, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { READABLE_WIDTH } from '../../shell/groupForm';
import { useForm, type Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { procedureLabel, useProcedure } from '../procedures/procedures';
import { limited, LONGEST } from '../procedures/textLimits';
import { StepList } from './StepList';
import { useCopySteps, type ManualSuggestionItem } from './manualSuggestions';

const PLACES = ['new', 'open'] as const;

type DraftEntry = Entry & { version: number };

/** Finds a procedure in use. Each one has a draft, also when it was never published. */
function DraftPicker(props: {
  value: DraftEntry | null; onChange: (entry: DraftEntry | null) => void; status: ReturnType<Form<string>['field']>['status'];
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useCallback(async (search: string): Promise<DraftEntry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/procedures', { params: { path: { orgId }, query } }));
    return items.map((item) => ({ id: item.id, label: procedureLabel(item), version: item.version }));
  }, [orgId]);
  return <RecordPicker {...props} label={t('workProcedure.title')} placeholder={t('workProcedure.find')} none={t('manualSteps.noDraft')} find={find} isRequired />;
}

/** The steps with a choice, and the draft that gets the chosen ones. No step is chosen in advance: each one is a decision of the person. */
export function CopySteps({ item: { id, version, steps, manual } }: { item: ManualSuggestionItem }) {
  const { t } = useTranslation();
  const copy = useCopySteps(id);
  const [chosen, setChosen] = useState<string[]>([]);
  const [draft, setDraft] = useState<DraftEntry | null>(null);
  // Is read again after a refusal, so the next try starts from the draft as it is then.
  const current = useProcedure(draft?.id ?? '', draft !== null);
  const form = useForm({
    initial: { steps: '', place: 'new', code: '', title: '', procedure: '' },
    required: ({ place }) => ['steps', ...(place === 'new' ? ['title', 'code'] as const : ['procedure'] as const)],
    serverNames: { steps: 'stepIds', procedure: 'procedureVersion' },
    submit: ({ place, code, title }) => copy({
      version,
      stepIds: steps.filter((step) => chosen.includes(step.id)).map((step) => step.id),
      ...(place === 'open' && draft
        ? { procedureId: draft.id, procedureVersion: current.data?.version ?? draft.version }
        : { code: code.trim(), title: title.trim() }),
    }),
  });
  const { status } = form.field('steps');
  return (
    <form {...form.formProps}>
      <VStack gap={4} width="100%" maxWidth={READABLE_WIDTH}>
        <UnsavedChanges isUnsaved={form.isUnsaved} />
        <StepList
          steps={steps}
          edition={manual.edition}
          choice={{
            chosen,
            isWrong: status !== undefined,
            onChange: (next) => {
              setChosen(next);
              form.set('steps', next.join(' '));
            },
          }}
        />
        {status && <FieldStatus type="error" variant="detached" message={chosen.length === 0 ? t('manualSteps.noneChosen') : status.message} />}
        <Heading level={4} accessibilityLevel={2}>{t('manualSteps.copyTitle')}</Heading>
        <Text type="supporting" color="secondary">{t('manualSteps.copyHelp')}</Text>
        <RadioList label={t('manualSteps.target')} value={form.values.place} onChange={(place) => form.set('place', oneOf(PLACES, place) ?? 'new')}>
          {PLACES.map((place) => <RadioListItem key={place} value={place} label={t(`manualSteps.targets.${place}`)} />)}
        </RadioList>
        {form.values.place === 'new'
          ? (
            <>
              <TextInput {...limited(form.field('title'), LONGEST.title)} label={t('procedures.name')} />
              <TextInput {...limited(form.field('code'), LONGEST.code)} label={t('locations.code')} description={t('procedures.codeHelp')} hasAutoCorrect={false} />
            </>
          )
          : (
            <DraftPicker
              value={draft}
              status={form.field('procedure').status}
              onChange={(entry) => {
                setDraft(entry);
                form.set('procedure', entry?.id ?? '');
              }}
            />
          )}
        <ProblemBanner error={form.error} texts={{ 'version.conflict': t('manualSteps.changed') }} />
        <Unconfirmed error={form.error} />
        <HStack>
          <Button type="submit" variant="primary" label={t('manualSteps.copy')} isLoading={form.isPending} />
        </HStack>
      </VStack>
    </form>
  );
}
