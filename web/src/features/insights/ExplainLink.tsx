import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import { newInsightAddress, useOffersInsights, type InsightSubject } from './insights';

/** Leads to the preview. It is only there for a person who may ask, and only while the organization offers explanations. */
export function ExplainLink({ subject, isAllowed }: { subject: InsightSubject; isAllowed: boolean }) {
  const { t } = useTranslation();
  const isOffered = useOffersInsights(isAllowed);
  return isOffered ? <Button label={t('insights.explain')} href={newInsightAddress(subject)} /> : null;
}
