import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SampleMark } from '../../shell/SampleMark';
import { useDates } from '../../shell/useDates';
import { assetEntry, placeName } from '../assets/assets';
import { jobGroups, myJobAddress, type MyJob } from '../workOrders/fulfilment';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS } from '../workOrders/workOrders';

function Job({ job }: { job: MyJob }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { id, number, title, status, priority, place, asset, dueAt, timeZone, isOverdue, isSample } = job;
  return (
    <ListItem
      href={myJobAddress(id)}
      label={title}
      description={(
        <VStack gap={1}>
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
            {isSample && <SampleMark />}
            <Text color="secondary">{`${t('requestCategories.priority')}: ${t(`priority.${priority}`)}`}</Text>
            <Text color="secondary">{number}</Text>
          </HStack>
          <Text color="secondary">{placeName(place)}</Text>
          {asset && <Text color="secondary">{assetEntry(t, asset).label}</Text>}
          {dueAt && <Text color="secondary">{t(isOverdue ? 'fieldWork.overdue' : 'fieldWork.due', { date: dateTimeIn(timeZone, dueAt) })}</Text>}
        </VStack>
      )}
    />
  );
}

/** The own work by what it asks for: what is running, what is late, what is due today, and the rest. */
export function JobGroups({ jobs, level = 2, isShort = false }: {
  jobs: readonly MyJob[];
  /** The level of the headings on the page. */
  level?: 2 | 3;
  /** Leaves out what can wait. */
  isShort?: boolean;
}) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { running, overdue, today, other } = jobGroups(jobs);
  const groups = [
    { name: statusName('InProgress'), items: running },
    { name: t('workMeasure.Overdue'), items: overdue },
    { name: t('workMeasure.DueToday'), items: today },
    { name: t('fieldWork.other'), items: isShort ? [] : other },
  ].filter(({ items }) => items.length > 0);
  return (
    <VStack gap={6} role="group" aria-label={t('fieldWork.title')}>
      {groups.map(({ name, items }) => (
        <VStack key={name} gap={2}>
          <Heading level={3} accessibilityLevel={level}>{name}</Heading>
          <List hasDividers aria-label={name}>{items.map((job) => <Job key={job.id} job={job} />)}</List>
        </VStack>
      ))}
    </VStack>
  );
}
