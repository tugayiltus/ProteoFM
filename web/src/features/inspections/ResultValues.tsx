import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { readLabel, readOriginal, type ReadPart } from '../procedures/readPart';
import { goToQuestion } from './questionId';
import type { InspectionSummary } from './results';
import { useScore } from './useScore';

interface Props {
  summary: InspectionSummary;
  conformityScore: number | null;
  hasCriticalFailure: boolean;
}

/** How much is filled, how good the answers are and whether a critical item failed. Three values, and none of them stands for another. */
export function ResultValues({ summary: { completion }, conformityScore, hasCriticalFailure }: Props) {
  const { t } = useTranslation();
  const write = useScore();
  const { answered, applicable, percent } = completion;
  const critical = t(hasCriticalFailure ? 'inspectionResult.criticalFailed' : 'inspectionResult.noCriticalFailed');
  return (
    <SettingsGroup title={t('inspections.result')} help={t('inspectionResult.valuesHelp')}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('inspectionResult.completion')}>
          {percent === null
            ? t('inspectionResult.nothingApplies')
            : `${write(percent)} · ${t('inspectionResult.answeredOf', { answered, applicable })}`}
        </MetadataListItem>
        <MetadataListItem label={t('inspectionResult.score')}>
          {conformityScore === null ? t('inspections.noScore') : write(conformityScore)}
        </MetadataListItem>
        <MetadataListItem label={t('inspections.critical')}>
          <StatusDot variant={hasCriticalFailure ? 'error' : 'success'} label={critical} /> <Text type="body">{critical}</Text>
        </MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

/** Every question without an answer and why, also those that may stay empty. Each entry leads to its question. */
export function ResultGaps({ summary: { unanswered, notApplicable }, read = readOriginal }: Pick<Props, 'summary'> & { read?: ReadPart }) {
  const { t } = useTranslation();
  const nameOf = ({ fieldId, itemCode, label }: Pick<InspectionSummary['unanswered'][number], 'fieldId' | 'itemCode' | 'label'>) => {
    const { text, lang } = readLabel({ id: fieldId, itemCode, label }, read);
    return <span lang={lang}>{text}</span>;
  };
  return (
    <>
      <SettingsGroup title={t('inspectionResult.unanswered')} help={t('inspectionResult.unansweredHelp')}>
        {unanswered.length === 0 && <Text color="secondary">{t('inspectionResult.noneUnanswered')}</Text>}
        {unanswered.length > 0 && (
          <List hasDividers aria-label={t('inspectionResult.unanswered')}>
            {unanswered.map((question) => (
              <ListItem
                key={question.fieldId}
                label={nameOf(question)}
                description={<Text type="supporting">{`${t(question.isRequired ? 'inspectionResult.required' : 'inspectionResult.optional')} · ${t(`inspectionResult.gap.${question.reason}`)}`}</Text>}
                onClick={() => goToQuestion(question.fieldId)}
              />
            ))}
          </List>
        )}
      </SettingsGroup>
      {notApplicable.length > 0 && (
        <SettingsGroup title={t('inspectionResult.notApplicable')} help={t('inspectionResult.notApplicableHelp')}>
          <List hasDividers aria-label={t('inspectionResult.notApplicable')}>
            {notApplicable.map((question) => (
              <ListItem
                key={question.fieldId}
                label={nameOf(question)}
                description={<Text type="supporting">{question.reason}</Text>}
                onClick={() => goToQuestion(question.fieldId)}
              />
            ))}
          </List>
        </SettingsGroup>
      )}
    </>
  );
}
