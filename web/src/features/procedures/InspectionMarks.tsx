import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { canFail, canWeigh, isOfType, LARGEST_WEIGHT, type Field } from './definition';

/** What a field means in an inspection. A mark that no longer fits stays in sight, so that it can be taken away. */
export function InspectionMarks({ field, onChange }: { field: Field; onChange: (field: Field) => void }) {
  const { t } = useTranslation();
  // The server refuses a mark at the wrong place even when it says no.
  const mark = (isOn: boolean) => (isOn ? true : null);
  return (
    <VStack gap={4}>
      {(!isOfType(field, 'picture') || field.mayBeNotApplicable) && (
        <CheckboxInput
          label={t('procedures.marks.notApplicable')}
          description={t('procedures.marks.notApplicableHelp')}
          value={field.mayBeNotApplicable ?? false}
          onChange={(isOn) => onChange({ ...field, mayBeNotApplicable: mark(isOn) })}
        />
      )}
      {(canWeigh(field) || field.weight != null) && (
        <EditorNumberInput
          label={t('procedures.marks.weight')}
          description={t('procedures.marks.weightHelp')}
          value={field.weight}
          min={1}
          max={LARGEST_WEIGHT}
          isIntegerOnly
          hasClear
          onChange={(weight) => onChange({ ...field, weight })}
        />
      )}
      {(canFail(field) || field.isCritical) && (
        <CheckboxInput
          label={t('procedures.marks.critical')}
          description={t('procedures.marks.criticalHelp')}
          value={field.isCritical ?? false}
          onChange={(isOn) => onChange({ ...field, isCritical: mark(isOn) })}
        />
      )}
      {(canFail(field) || field.needsPhotoOnFailure) && (
        <CheckboxInput
          label={t('procedures.marks.photo')}
          description={t('procedures.marks.photoHelp')}
          value={field.needsPhotoOnFailure ?? false}
          onChange={(isOn) => onChange({ ...field, needsPhotoOnFailure: mark(isOn) })}
        />
      )}
      {(field.documentId || field.videoId || field.mustReview) && (
        <CheckboxInput
          label={t('procedures.marks.review')}
          description={t('procedures.marks.reviewHelp')}
          value={field.mustReview ?? false}
          onChange={(isOn) => onChange({ ...field, mustReview: mark(isOn) })}
        />
      )}
    </VStack>
  );
}
