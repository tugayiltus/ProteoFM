import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useStatusName } from '../workOrders/useStatusName';
import { workOrderAddress } from '../workOrders/workOrders';
import { RuleDialog } from './RuleDialog';
import type { MeterDetails, MeterRule, MeterWork } from './meters';
import { useAmounts } from './useAmounts';

/** A work order that can be opened. */
export function WorkLink({ work: { id, number, status } }: { work: MeterWork }) {
  const statusName = useStatusName();
  return (
    <HStack gap={1} wrap="wrap">
      <Link href={workOrderAddress(id)}>{number}</Link>
      <Text color="secondary">{statusName(status)}</Text>
    </HStack>
  );
}

function Use({ unit, use }: { unit: string; use: NonNullable<MeterRule['use']> }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const { lastValue, lastAt, target, remaining } = use;
  return (
    <>
      <MetadataListItem label={t(lastAt ? 'meters.lastMaintenance' : 'meters.countFrom')}>
        {lastAt ? `${amount(lastValue, unit)}, ${dateTime(lastAt)}` : amount(lastValue, unit)}
      </MetadataListItem>
      <MetadataListItem label={t('meters.target')}>{amount(target, unit)}</MetadataListItem>
      <MetadataListItem label={t('meters.remaining')}>
        {remaining === null && t('meters.noReading')}
        {remaining !== null && (remaining > 0 ? amount(remaining, unit) : t('meters.reachedBy', { value: amount(-remaining, unit) }))}
      </MetadataListItem>
    </>
  );
}

/** What makes work from the readings. For a rule by use also the last maintenance, the next target and what is left until then. */
export function MeterRules({ meter, canManage }: { meter: MeterDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const [open, setOpen] = useState<MeterRule | 'new' | null>(null);
  const { unit } = meter.meter;
  return (
    <VStack gap={3}>
      <HStack gap={3} justify="between" wrap="wrap">
        <Heading level={2}>{t('meters.rules')}</Heading>
        {canManage && meter.meter.isActive && <Button label={t('meters.addRule')} onClick={() => setOpen('new')} />}
      </HStack>
      {meter.rules.length === 0 && <Text>{t('meters.noRules')}</Text>}
      {meter.rules.map((rule) => (
        <Card key={rule.id}>
          <VStack gap={3}>
            <HStack gap={2} justify="between" wrap="wrap">
              <HStack gap={2} wrap="wrap">
                <Heading level={3}>{rule.title}</Heading>
                {!rule.isActive && <Badge label={t('locations.inactive')} />}
              </HStack>
              {canManage && <Button label={t('meters.editRuleNamed', { name: rule.title })} onClick={() => setOpen(rule)} />}
            </HStack>
            <MetadataList label={HALF_FOR_LABELS}>
              <MetadataListItem label={t('meters.when')}>
                {`${t(`meters.condition.${rule.condition}`)}: ${amount(rule.threshold, unit)}`}
              </MetadataListItem>
              {rule.use && <Use unit={unit} use={rule.use} />}
              <MetadataListItem label={t('approvals.team')}>{rule.team.name}</MetadataListItem>
              {rule.openWork && <MetadataListItem label={t('locations.openWork')}><WorkLink work={rule.openWork} /></MetadataListItem>}
            </MetadataList>
          </VStack>
        </Card>
      ))}
      {open && <RuleDialog meter={meter} {...(open !== 'new' && { edited: open })} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
