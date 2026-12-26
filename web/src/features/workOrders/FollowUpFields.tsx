import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { allFields, typeOf } from '../procedures/definition';
import { useVersion, type ProcedureEntry } from '../procedures/procedures';
import { useFocusAfterRemoval } from '../procedures/useFocusAfterRemoval';
import { TemplatePicker, type TemplateEntry } from './TemplatePicker';

/** A question and the template for the work that can follow from its answer. */
export interface FollowUp { key: string; fieldId: string; template: TemplateEntry | null }

interface Props {
  procedure: ProcedureEntry;
  /** The template that is being edited. It cannot follow itself. */
  ownId: string | undefined;
  followUps: readonly FollowUp[];
  onChange: (next: FollowUp[]) => void;
  /** A refusal of the server counts for all of them together. */
  status: ReturnType<Form<string>['field']>['status'];
}

const shownStatus = (status: Props['status']) => (status ? { status } : {});

/** The work that can follow from the answers to a procedure. */
export function FollowUpFields({ procedure, ownId, followUps, onChange, status }: Props) {
  const { t } = useTranslation();
  const { data, error } = useVersion(procedure.id, procedure.number);
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval();
  // Nobody answers a picture.
  const questions = data ? allFields(data.definition).filter((field) => typeOf(field) !== 'picture') : [];
  const missing = { type: 'error' as const, message: t('fieldError.required') };
  const isAnyEmpty = followUps.some(({ fieldId, template }) => !fieldId || !template);
  const emptyStatus = status && isAnyEmpty ? missing : status;
  const fullStatus = isAnyEmpty ? undefined : status;
  const change = (key: string, next: Partial<FollowUp>) => onChange(followUps.map((one) => (one.key === key ? { ...one, ...next } : one)));
  const optionsFor = (fieldId: string) => {
    const taken = new Set(followUps.map((one) => one.fieldId).filter((id) => id !== fieldId));
    const options = questions.filter(({ id }) => !taken.has(id)).map(({ id, label }) => ({ value: id, label }));
    const isLost = data && fieldId && !questions.some(({ id }) => id === fieldId);
    return isLost ? [{ value: fieldId, label: t('templates.lostQuestion') }, ...options] : options;
  };
  return (
    <VStack gap={4} role="group" aria-label={t('templates.followUps')}>
      <VStack gap={1}>
        <Text type="label">{t('templates.followUps')}</Text>
        <Text type="supporting" color="secondary">{t('templates.followUpsHelp')}</Text>
      </VStack>
      <ProblemBanner error={error} />
      {followUps.map(({ key, fieldId, template }, index) => (
        <VStack key={key} gap={2} role="group" aria-label={t('templates.followUp', { number: index + 1 })}>
          <Selector
            label={t('templates.onQuestion')}
            value={fieldId}
            placeholder={t('common.choose')}
            options={optionsFor(fieldId)}
            onChange={(value) => change(key, { fieldId: value })}
            isRequired
            hasSearch
            {...shownStatus(fieldId ? fullStatus : emptyStatus)}
          />
          <TemplatePicker
            label={t('templates.opens')}
            value={template}
            onChange={(next) => change(key, { template: next })}
            status={template ? fullStatus : emptyStatus}
            isRequired
            ownId={ownId}
          />
          <HStack>
            <Button
              ref={partOf(key)}
              label={t('templates.removeFollowUp', { number: index + 1 })}
              variant="ghost"
              onClick={() => {
                onRemoved(followUps.map((one) => one.key), index);
                onChange(followUps.filter((one) => one.key !== key));
              }}
            />
          </HStack>
        </VStack>
      ))}
      <HStack>
        <Button
          ref={addButton}
          label={t('templates.addFollowUp')}
          isDisabled={!data || followUps.length >= questions.length}
          onClick={() => onChange([...followUps, { key: crypto.randomUUID(), fieldId: '', template: null }])}
        />
      </HStack>
    </VStack>
  );
}
