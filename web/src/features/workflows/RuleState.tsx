import { Badge } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';
import type { AutomationRule } from './workflows';

/** Whether a version of the rule acts now, and which one. */
export function RuleState({ rule: { isActive, publishedNumber } }: { rule: AutomationRule }) {
  const { t } = useTranslation();
  if (isActive) {
    return <Badge variant="success" label={t('workflows.rules.inForce', { number: publishedNumber })} />;
  }

  return <Badge label={t(publishedNumber > 0 ? 'workflows.rules.stopped' : 'workflows.rules.unpublished')} />;
}
