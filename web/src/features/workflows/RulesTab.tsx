import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RuleDialog } from './RuleDialog';
import { RuleState } from './RuleState';
import { ruleAddress, useRules, type AutomationRule } from './workflows';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 180;

type Row = AutomationRule & Record<string, unknown>;

/** The rules of the organization. Everything about one of them stands on its own page. */
export function RulesTab() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { data, error } = useRules();
  const [isAdding, setIsAdding] = useState(false);
  return (
    <>
      <Text type="supporting">{t('workflows.rules.help')}</Text>
      <HStack><Button label={t('workflows.rules.add')} variant="primary" onClick={() => setIsAdding(true)} /></HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('workflows.rules.none')} description={t('workflows.rules.noneHelp')} headingLevel={2} />}
      {data && data.length > 0 && (
        <RecordTable<Row>
          aria-label={t('workflows.tab.rules')}
          data={data}
          idKey="id"
          columns={[
            {
              key: 'name', header: t('workflows.rules.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, name }) => <Link href={ruleAddress(id)}>{name}</Link>,
            },
            {
              key: 'trigger', header: t('workflows.rules.trigger'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ definition: { trigger } }) => <Text>{t(`workflows.rules.triggers.${trigger}`)}</Text>,
            },
            {
              key: 'action', header: t('workflows.rules.action'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ definition: { action } }) => <Text>{t(`workflows.rules.actions.${action.kind}`)}</Text>,
            },
            {
              key: 'state', header: t('workflows.rules.state'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (rule) => <RuleState rule={rule} />,
            },
          ]}
        />
      )}
      {isAdding && (
        <RuleDialog
          source={null}
          onClose={() => setIsAdding(false)}
          onSaved={({ id }) => void navigate(ruleAddress(id))}
        />
      )}
    </>
  );
}
