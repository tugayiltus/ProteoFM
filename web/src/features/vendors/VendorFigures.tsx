import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useVendorOverview } from './vendors';

const BEST_SCORE = 5;

/** How well the vendor works, at the sites of this person. Where nothing was measured yet it says so instead of a zero. */
export function VendorFigures({ id }: { id: string }) {
  const { t, i18n } = useTranslation();
  const { data, error } = useVendorOverview(id);
  const share = ({ met, measured }: { met: number; measured: number }) => (
    measured === 0 ? t('vendors.notMeasured') : t('vendors.inTime', { met, count: measured })
  );
  const number = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 1 });
  return (
    <SettingsGroup title={t('vendors.figures')} help={t('vendors.figuresHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('vendors.openJobs')}>{data.openJobs}</MetadataListItem>
          <MetadataListItem label={t('vendors.completedJobs')}>{data.completedJobs}</MetadataListItem>
          <MetadataListItem label={t('vendors.firstAnswer')}>{share(data.response)}</MetadataListItem>
          <MetadataListItem label={t('vendors.serviceLevel')}>{share(data.service)}</MetadataListItem>
          <MetadataListItem label={t('vendors.rating')}>
            {data.averageScore === null
              ? t('vendors.noRating')
              : t('vendors.ratingOf', { score: number.format(data.averageScore), best: BEST_SCORE, count: data.ratings })}
          </MetadataListItem>
          <MetadataListItem label={t('vendors.spending')}>
            {data.spending.length === 0
              ? t('vendors.noSpending')
              : data.spending.map(({ currency, amount }) => (
                <Text key={currency}>{new Intl.NumberFormat(i18n.language, { style: 'currency', currency }).format(amount)}</Text>
              ))}
          </MetadataListItem>
        </MetadataList>
      )}
    </SettingsGroup>
  );
}
