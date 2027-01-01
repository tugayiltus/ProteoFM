import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useOrgId } from '../assets/assets';
import { contentAddress } from '../files/files';
import { askForPartAddress } from '../purchasing/purchasing';
import { useMoney } from '../purchasing/useMoney';
import { workOrderAddress, type WorkOrderDetails } from '../workOrders/workOrders';
import { PartName } from './PartName';
import { stateOf, useWorkMaterials, type WorkMaterialPart, type WorkMaterials as Materials } from './materials';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const AMOUNT_WIDTH = 110;
const MISSING_WIDTH = 160;

type Row = WorkMaterialPart & Record<string, unknown>;

function Parts({ workOrder, materials: { parts, isEnough, canRequestPurchase } }: { workOrder: WorkOrderDetails; materials: Materials }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const seesStock = isEnough !== null;
  const column = (key: 'needed' | 'spare' | 'reserved' | 'used' | 'available', header: string) => ({
    key,
    header,
    width: proportional(1, { minWidth: AMOUNT_WIDTH }),
    renderCell: (part: Row) => {
      const value = part[key];
      return <Text>{value === null ? '–' : amount(value, part.unit)}</Text>;
    },
  });
  return (
    <RecordTable<Row>
      aria-label={t('workMaterials.title')}
      data={parts}
      idKey="partId"
      columns={[
        {
          key: 'name',
          header: t('parts.part'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ partId, sku, name, needsSerial }) => (
            <VStack gap={1}>
              <PartName id={partId} sku={sku} name={name} isLinked={seesStock} />
              {needsSerial && <Text type="supporting" color="secondary">{t('workMaterials.needsSerial')}</Text>}
            </VStack>
          ),
        },
        column('needed', t('workParts.needed')),
        column('spare', t('templateMaterials.spare')),
        column('reserved', t('workParts.reserved')),
        column('used', t('workParts.used')),
        ...(seesStock ? [
          column('available', t('stock.available')),
          {
            key: 'missing',
            header: t('workMaterials.missing'),
            width: proportional(1, { minWidth: MISSING_WIDTH }),
            renderCell: ({ partId, sku, unit, missing }: Row) => (
              <VStack gap={1}>
                <Text weight={missing ? 'semibold' : 'normal'}>{amount(missing ?? 0, unit)}</Text>
                {missing !== null && missing > 0 && canRequestPurchase && (
                  <Link href={askForPartAddress({ partId, facilityId: workOrder.facilityId, quantity: missing, workOrderId: workOrder.id })}>
                    {t('purchases.askFor', { sku })}
                  </Link>
                )}
              </VStack>
            ),
          },
        ] : []),
      ]}
    />
  );
}

/** What the template or an earlier work has given to this one: parts, an estimate, a document, a vendor and a reason. */
export function WorkMaterials({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { money } = useMoney();
  const { data, error } = useWorkMaterials(workOrder.id);
  if (error) {
    return <SettingsGroup title={t('workMaterials.title')}><ProblemBanner error={error} /></SettingsGroup>;
  }

  if (!data) {
    return null;
  }

  const { parts, expectedCost, currency, document, vendor, followUp } = data;
  const hasMore = expectedCost !== null || document !== null || vendor !== null || followUp !== null;
  if (parts.length === 0 && !hasMore) {
    return null;
  }

  return (
    <SettingsGroup title={t('workMaterials.title')} help={t('workMaterials.help')}>
      {parts.length > 0 && (
        <>
          <Text weight="semibold">{t(`workMaterials.${stateOf(data)}`)}</Text>
          <Parts workOrder={workOrder} materials={data} />
        </>
      )}
      {hasMore && (
        <MetadataList label={HALF_FOR_LABELS}>
          {expectedCost !== null && currency !== null && (
            <MetadataListItem label={t('workMaterials.expectedCost')}>
              {t('workMaterials.notACost', { amount: money(expectedCost, currency) })}
            </MetadataListItem>
          )}
          {document && (
            <MetadataListItem label={t('workMaterials.document')}>
              <Link href={contentAddress(orgId, document.id)}>{document.name}</Link>
            </MetadataListItem>
          )}
          {vendor && <MetadataListItem label={t('workMaterials.vendor')}>{vendor.name}</MetadataListItem>}
          {followUp && <MetadataListItem label={t('workMaterials.followUp')}>{followUp.reason}</MetadataListItem>}
          {followUp?.serial && <MetadataListItem label={t('assets.serialNumber')}>{followUp.serial}</MetadataListItem>}
          {followUp?.origin && (
            <MetadataListItem label={t('workMaterials.origin')}>
              <Link href={workOrderAddress(followUp.origin.id)}>{followUp.origin.name}</Link>
            </MetadataListItem>
          )}
        </MetadataList>
      )}
      {followUp?.needsService && <Text>{t('workMaterials.service')}</Text>}
    </SettingsGroup>
  );
}
