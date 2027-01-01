import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState, type ComponentProps } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { StickyBar } from '../../shell/StickyBar';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { allFields, type Field } from '../procedures/definition';
import { readLabel, type ReadPart } from '../procedures/readPart';
import { FollowUpNeeds } from './FollowUpNeeds';
import { filledNeeds, type Needs } from './followUps';
import { useInspectionChanges, type InspectionDetails, type QuestionForm } from './inspections';
import { goToQuestion } from './questionId';
import { isUnseen } from './reviews';
import { FOLLOW_UP, useMarkPending, type MarkPending } from './usePending';

interface Props {
  inspection: InspectionDetails;
  form: QuestionForm;
  isSaved: boolean;
  isChecked: boolean;
  onCheck: () => void;
  onPending: MarkPending;
  read: ReadPart;
  bar: ComponentProps<typeof StickyBar>['bar'];
}

/** What is still missing, each entry with the way to its question, and the button that hands the inspection in. */
export function HandIn({ inspection, form, isSaved, isChecked, onCheck, onPending, read, bar }: Props) {
  const { t } = useTranslation();
  const [isAsking, setIsAsking] = useState(false);
  const [needs, setNeeds] = useState<Needs>({});
  const { orgId, read: readAgain, send } = useInspectionChanges(inspection.id);
  const { id, version } = inspection;
  const states = new Map(inspection.fields.filter(({ isVisible }) => isVisible).map((state) => [state.fieldId, state]));
  const fields = allFields(form.definition).filter((field) => states.has(field.id));
  const outside = fields.filter((field) => states.get(field.id)?.isOutsideExpected);
  useMarkPending(onPending, FOLLOW_UP, filledNeeds(outside, needs).length > 0);
  const handIn = useMutation({
    mutationFn: async () => {
      const followUps = filledNeeds(outside, needs);
      const body = { version, ...(followUps.length > 0 && { followUps }) };
      try {
        await send(['hand in', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/submit', { params: { path: { orgId, id } }, body, headers }))
        ));
      } catch (error) {
        if (error instanceof ApiError && !isPassing(error)) {
          // The reasons stand at the questions once the present state is here.
          await readAgain();
        }

        throw error;
      }
    },
  });
  const faultOf = (field: Field) => states.get(field.id)?.fault ?? (isUnseen(field, inspection) ? 'NotReviewed' : null);
  const open = fields.filter((field) => faultOf(field) !== null);
  const press = () => {
    onCheck();
    handIn.reset();
    if (open.length === 0) {
      setIsAsking(true);
    }
  };
  return (
    <>
      <SettingsGroup title={t('inspections.handIn.title')}>
        <Text>{open.length > 0 ? t('inspections.handIn.open', { count: open.length }) : t('inspections.handIn.ready')}</Text>
        {open.length > 0 && (
          <List>
            {open.map((field) => {
              const fault = faultOf(field);
              const { text, lang } = readLabel(field, read);
              return (
                <ListItem
                  key={field.id}
                  label={<span lang={lang}>{text}</span>}
                  {...(fault && { description: <Text type="supporting">{t(`procedures.answerFaults.${fault}`)}</Text> })}
                  onClick={() => goToQuestion(field.id)}
                />
              );
            })}
          </List>
        )}
        <FollowUpNeeds fields={outside} needs={needs} onChange={setNeeds} read={read} />
        <ProblemBanner error={handIn.error} />
        <Unconfirmed error={handIn.error} />
      </SettingsGroup>
      <StickyBar bar={bar}>
        <Button label={t('inspections.handIn.send')} variant="primary" isDisabled={!isSaved} isLoading={handIn.isPending} onClick={press} />
        {!isSaved && <Text color="secondary">{t('inspections.handIn.saveFirst')}</Text>}
        {isSaved && open.length > 0 && (isChecked
          ? <Text role="status" weight="semibold">{t('inspections.handIn.first')}</Text>
          : <Text color="secondary">{t('inspections.handIn.left', { count: open.length })}</Text>)}
      </StickyBar>
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('inspections.handIn.send')}
        description={t('inspections.handIn.question')}
        actionLabel={t('inspections.handIn.send')}
        actionVariant="primary"
        cancelLabel={t('common.cancel')}
        onAction={() => {
          // Closed first, so that the focus is back on the button. A question that leaves together with the form leads it to some other control.
          setIsAsking(false);
          handIn.mutate();
        }}
      />
    </>
  );
}
