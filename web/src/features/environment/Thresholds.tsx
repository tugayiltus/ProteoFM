import { Badge } from '@astryxdesign/core/Badge';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { THRESHOLD_COLORS, useAmount, type ObligationDetails, type ThresholdItem } from './environment';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

function Threshold({ threshold, unit }: { threshold: ThresholdItem; unit: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmount();
  const { least, most, basis, state, isCurrent, writtenBy, writtenAt, decidedBy, decidedAt, refusalReason } = threshold;
  return (
    <VStack gap={1}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={THRESHOLD_COLORS[state]} label={t(`environment.limitStates.${state}`)} />
        {isCurrent && <Badge variant="success" label={t('environment.isCurrent')} />}
      </HStack>
      {least !== null && <Text>{`${t('environment.least')}: ${amount(least, unit)}`}</Text>}
      {most !== null && <Text>{`${t('environment.most')}: ${amount(most, unit)}`}</Text>}
      <Text style={WRITTEN}>{`${t('environment.basis')}: ${basis}`}</Text>
      <Text type="supporting">{`${t('workOrders.enteredBy')}: ${writtenBy ?? t('workPage.formerMember')}, ${dateTime(writtenAt)}`}</Text>
      {decidedAt && <Text type="supporting">{`${t('environment.decidedBy')}: ${decidedBy ?? t('workPage.formerMember')}, ${dateTime(decidedAt)}`}</Text>}
      {refusalReason && <Text style={WRITTEN}>{`${t('approvals.reason')}: ${refusalReason}`}</Text>}
    </VStack>
  );
}

/** Every limit that the organization has set, the refused ones too. */
export function Thresholds({ obligation: { item, thresholds } }: { obligation: ObligationDetails }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('environment.limits')} help={t('environment.limitsHelp')}>
      {!thresholds.some(({ isCurrent }) => isCurrent) && <Text>{t('environment.noLimits')}</Text>}
      {thresholds.length > 0 && (
        <List aria-label={t('environment.limits')} hasDividers>
          {thresholds.map((one) => (
            <ListItem key={one.id} label={t('environment.limitNumber', { number: one.number })} description={<Threshold threshold={one} unit={item.unit} />} />
          ))}
        </List>
      )}
    </SettingsGroup>
  );
}
