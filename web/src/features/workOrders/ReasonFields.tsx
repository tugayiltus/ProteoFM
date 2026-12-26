import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';

type Name = 'diagnosis' | 'reason' | 'isRequired';

/** Why one work needs another. The answer to the last question is kept as text, like every value of a form. */
export function ReasonFields({ field, set }: { field: Form<Name>['field']; set: Form<Name>['set'] }) {
  const { t } = useTranslation();
  return (
    <>
      <TextArea {...field('diagnosis')} label={t('dependents.diagnosis')} description={t('dependents.diagnosisHelp')} />
      <TextArea {...field('reason')} label={t('approvals.reason')} description={t('dependents.reasonHelp')} />
      <CheckboxInput
        label={t('dependents.mustBeDone')}
        value={field('isRequired').value === 'true'}
        onChange={(value) => set('isRequired', String(value))}
      />
    </>
  );
}
