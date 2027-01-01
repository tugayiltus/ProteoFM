import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { findingAddress } from '../findings/findings';
import { inspectionAddress } from '../inspections/inspections';
import { workOrderAddress } from '../workOrders/workOrders';
import {
  certificateAddress, controlAddress, type CalibrationItem, type CertificateItem, type ControlPlanItem, type LastControlItem,
} from './controls';
import { AssetLink, CertificateBadge, Inspector, LastControlBadge, PlanState, ToleranceBadge } from './labels';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ASSIGN_WIDTH = 180;
const STATE_WIDTH = 156;
const wide = proportional(2, { minWidth: TITLE_WIDTH });
const narrow = proportional(1, { minWidth: CELL_WIDTH });
/** As wide as the longest text of a badge. */
const badge = proportional(1, { minWidth: STATE_WIDTH });

interface Props<T> { label: string; items: T[]; /** On the card of an asset every row is about that asset. */ isOfAsset?: boolean }

export function ControlTable({ label, items, isOfAsset = false }: Props<ControlPlanItem>) {
  const { t } = useTranslation();
  const { day } = useDates();
  return (
    <RecordTable<ControlPlanItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'title', header: t('checks.control'), width: wide,
          renderCell: ({ id, title, type }) => (
            <VStack gap={0}>
              <Link href={controlAddress(id)}>{title}</Link>
              <Text type="supporting" color="secondary">{t(`checks.type.${type}`)}</Text>
            </VStack>
          ),
        },
        ...(isOfAsset ? [] : [{
          key: 'asset', header: t('requests.asset'), width: wide, renderCell: ({ asset }: ControlPlanItem) => <AssetLink asset={asset} />,
        }]),
        { key: 'state', header: t('requests.status'), width: badge, renderCell: ({ state }) => <PlanState state={state} /> },
        { key: 'nextDueOn', header: t('checks.nextDueOn'), width: narrow, renderCell: ({ nextDueOn }) => <Text>{day(nextDueOn)}</Text> },
        { key: 'inspector', header: t('checks.inspector'), width: narrow, renderCell: (plan) => <Inspector of={plan} /> },
      ]}
    />
  );
}

export function CertificateTable({ label, items, isOfAsset = false }: Props<CertificateItem>) {
  const { t } = useTranslation();
  const { day } = useDates();
  return (
    <RecordTable<CertificateItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        { key: 'name', header: t('checks.certificate'), width: wide, renderCell: ({ id, name }) => <Link href={certificateAddress(id)}>{name}</Link> },
        ...(isOfAsset ? [] : [{
          key: 'asset', header: t('requests.asset'), width: wide, renderCell: ({ asset }: CertificateItem) => <AssetLink asset={asset} />,
        }]),
        { key: 'state', header: t('requests.status'), width: badge, renderCell: ({ state }) => <CertificateBadge state={state} /> },
        { key: 'validUntil', header: t('checks.validUntil'), width: narrow, renderCell: ({ validUntil }) => <Text>{day(validUntil)}</Text> },
      ]}
    />
  );
}

export function CalibrationTable({ label, items, isOfAsset = false }: Props<CalibrationItem>) {
  const { t, i18n } = useTranslation();
  const { dateTime } = useDates();
  const account = useSignedIn();
  // Every digit counts here: a rounded value could stand on the other side of the tolerance.
  const write = (value: number, unit: string) => `${new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 20 }).format(value)} ${unit}`;
  return (
    <RecordTable<CalibrationItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'name', header: t('checks.measurement'), width: wide,
          renderCell: ({ name, note }) => (
            <VStack gap={0}>
              <Text>{name}</Text>
              {note && <Text type="supporting" color="secondary">{note}</Text>}
            </VStack>
          ),
        },
        ...(isOfAsset ? [] : [{
          key: 'asset', header: t('requests.asset'), width: wide, renderCell: ({ asset }: CalibrationItem) => <AssetLink asset={asset} />,
        }]),
        {
          key: 'measuredValue', header: t('checks.measuredValue'), width: wide,
          renderCell: ({ measuredValue, referenceValue, tolerance, unit }) => (
            <VStack gap={0}>
              <Text>{write(measuredValue, unit)}</Text>
              <Text type="supporting" color="secondary">
                {t('checks.expected', { value: write(referenceValue, unit), tolerance: write(tolerance, unit) })}
              </Text>
            </VStack>
          ),
        },
        {
          key: 'isWithinTolerance', header: t('inspections.result'), width: badge,
          renderCell: ({ isWithinTolerance, findingId, facilityId }) => (
            <VStack gap={1}>
              <HStack><ToleranceBadge isWithin={isWithinTolerance} /></HStack>
              {findingId && isAllowedIn(account, 'ViewWorkOrders', facilityId) && <Link href={findingAddress(findingId)}>{t('findings.finding')}</Link>}
            </VStack>
          ),
        },
        {
          key: 'measuredAt', header: t('checks.measuredAt'), width: narrow,
          renderCell: ({ measuredAt, createdBy }) => (
            <VStack gap={0}>
              <Text>{dateTime(measuredAt)}</Text>
              <Text type="supporting" color="secondary">{createdBy ?? t('workPage.formerMember')}</Text>
            </VStack>
          ),
        },
      ]}
    />
  );
}

export function LastControlTable({ label, items, onAssign }: Props<LastControlItem> & { onAssign: (item: LastControlItem) => void }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <RecordTable<LastControlItem & Record<string, unknown>>
      aria-label={label}
      idKey="id"
      data={items}
      columns={[
        {
          key: 'work', header: t('checks.work'), width: wide,
          renderCell: ({ work }) => <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link>,
        },
        {
          key: 'procedure', header: t('checks.form'), width: wide,
          renderCell: ({ procedure, inspection }) => (
            inspection ? <Link href={inspectionAddress(inspection.id)}>{procedure.title}</Link> : <Text>{procedure.title}</Text>
          ),
        },
        {
          key: 'state', header: t('requests.status'), width: badge,
          renderCell: ({ state, previousId }) => (
            <HStack gap={1} wrap="wrap">
              <LastControlBadge state={state} />
              {previousId && <Badge variant="neutral" label={t('checks.repeated')} />}
            </HStack>
          ),
        },
        { key: 'finishedAt', header: t('checks.finishedAt'), width: narrow, renderCell: ({ finishedAt }) => <Text>{dateTime(finishedAt)}</Text> },
        {
          key: 'actions', header: t('checks.inspector'), width: proportional(1, { minWidth: ASSIGN_WIDTH }),
          renderCell: (item) => (item.canAssign
            ? (
              <Button label={t('checks.assignNamed', { work: `${item.work.number} ${item.work.title}` })} onClick={() => onAssign(item)}>
                {t('checks.assign')}
              </Button>
            )
            : <Text>{item.inspection?.assigneeName ?? '–'}</Text>),
        },
      ]}
    />
  );
}
