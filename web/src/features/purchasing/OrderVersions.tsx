import { Badge } from '@astryxdesign/core/Badge';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { PartName } from '../parts/PartName';
import { useAmounts } from '../parts/useAmounts';
import type { OrderDetails, OrderLine, OrderVersion } from './purchasing';
import { useMoney } from './useMoney';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const AMOUNT_WIDTH = 150;

function LinePrice({ line: { price, unit, net, tax, gross }, currency }: { line: OrderLine; currency: string }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { money, percent } = useMoney();
  return (
    <VStack gap={1}>
      {gross !== null && <Text weight="semibold">{t('purchases.withTax', { amount: money(gross, currency) })}</Text>}
      {net !== null && <Text>{t('purchases.withoutTax', { amount: money(net, currency) })}</Text>}
      {tax !== null && price && <Text color="secondary">{t('purchases.taxOf', { amount: money(tax, currency), rate: percent(price.taxPercent) })}</Text>}
      {price && (
        <Text color="secondary">
          {t('purchases.priceForPack', { price: money(price.packPrice, currency), size: amount(price.packSize, unit) })}
        </Text>
      )}
    </VStack>
  );
}

function Lines({ version, name }: { version: OrderVersion; name: string }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { lines, totals } = version;
  return (
    <RecordTable<OrderLine & Record<string, unknown>>
      aria-label={name}
      data={lines}
      idKey="id"
      columns={[
        {
          key: 'partName',
          header: t('parts.part'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ partId, sku, partName, price }) => (
            <VStack gap={1}>
              <PartName id={partId} sku={sku} name={partName} />
              {price?.vendorCode && <Text color="secondary">{t('purchases.codeOf', { code: price.vendorCode })}</Text>}
            </VStack>
          ),
        },
        {
          key: 'quantity',
          header: t('stock.quantity'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ quantity, received, unit }) => (
            <VStack gap={1}>
              <Text>{amount(quantity, unit)}</Text>
              {received > 0 && <Text color="secondary">{t('purchases.receivedOf', { amount: amount(received, unit) })}</Text>}
            </VStack>
          ),
        },
        ...(totals === null ? [] : [{
          key: 'gross',
          header: t('purchases.prices'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: (line: OrderLine) => <LinePrice line={line} currency={totals.currency} />,
        }]),
      ]}
    />
  );
}

function Terms({ version: { totals, deliveryAddress, invoiceAddress, note } }: { version: OrderVersion }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      {totals && <MetadataListItem label={t('purchases.netTotal')}>{money(totals.net, totals.currency)}</MetadataListItem>}
      {totals && <MetadataListItem label={t('purchases.taxTotal')}>{money(totals.tax, totals.currency)}</MetadataListItem>}
      {totals && <MetadataListItem label={t('purchases.grossTotal')}>{money(totals.gross, totals.currency)}</MetadataListItem>}
      <MetadataListItem label={t('purchases.deliveryAddress')}>{deliveryAddress}</MetadataListItem>
      <MetadataListItem label={t('purchases.invoiceAddress')}>{invoiceAddress}</MetadataListItem>
      {note && <MetadataListItem label={t('purchases.vendorNote')}>{note}</MetadataListItem>}
    </MetadataList>
  );
}

/** Who wrote a version and what was decided about it. This stays, also when a later version takes its place. */
function Decision({ version }: { version: OrderVersion }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { writtenBy, createdAt, submittedBy, submittedAt, decision, decidedBy, decidedAt, decisionReason } = version;
  const by = (name: string | null) => name ?? t('purchases.somebody');
  return (
    <VStack gap={1}>
      <Text>{t('purchases.writtenBy', { name: by(writtenBy), when: dateTime(createdAt) })}</Text>
      {submittedAt && <Text>{t('purchases.submittedBy', { name: by(submittedBy), when: dateTime(submittedAt) })}</Text>}
      {decision && decidedAt && (
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Badge variant={decision === 'Approved' ? 'success' : 'error'} label={t(`purchases.decisions.${decision}`)} />
          <Text>{t('purchases.decidedBy', { name: by(decidedBy), when: dateTime(decidedAt) })}</Text>
        </HStack>
      )}
      {decisionReason && <Text>{t('purchases.because', { reason: decisionReason })}</Text>}
    </VStack>
  );
}

/** The version that counts now, and below it the earlier ones with their decisions. */
export function OrderVersions({ details: { order, versions, sentVersion } }: { details: OrderDetails }) {
  const { t } = useTranslation();
  const [current, ...earlier] = [...versions].sort((one, other) => other.number - one.number);
  return (
    <>
      {current && (
        <SettingsGroup title={t('purchases.version', { number: current.number })}>
          <Decision version={current} />
          <Terms version={current} />
          <Lines version={current} name={t('purchases.lines')} />
        </SettingsGroup>
      )}
      {earlier.length > 0 && (
        <SettingsGroup title={t('purchases.earlierVersions')} help={t('purchases.earlierVersionsHelp')}>
          {earlier.map((version) => {
            const name = t('purchases.version', { number: version.number });
            return (
              <VStack key={version.number} gap={3} role="group" aria-label={name}>
                <HStack gap={2} vAlign="center" wrap="wrap">
                  <Text weight="semibold">{name}</Text>
                  {version.number === sentVersion && order.currentVersion !== sentVersion && (
                    <Badge variant="info" label={t('purchases.lastSent')} />
                  )}
                </HStack>
                <Decision version={version} />
                <Terms version={version} />
                <Lines version={version} name={t('purchases.linesOf', { name })} />
              </VStack>
            );
          })}
        </SettingsGroup>
      )}
    </>
  );
}
