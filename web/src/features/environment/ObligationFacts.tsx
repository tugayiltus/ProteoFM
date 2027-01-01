import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { canReadProcedures, procedureAddress } from '../procedures/procedures';
import { PERIOD_STATES, type ObligationItem } from './environment';

/** What has to be recorded, by whom and how often. */
export function ObligationFacts({ item }: { item: ObligationItem }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const account = useSignedIn();
  return (
    <SettingsGroup title={t('environment.facts')}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('members.site')}>{item.facilityName}</MetadataListItem>
        <MetadataListItem label={t('environment.medium')}>{t(`environment.mediums.${item.medium}`)}</MetadataListItem>
        <MetadataListItem label={t('environment.source')}>{item.source}</MetadataListItem>
        <MetadataListItem label={t('workOrders.responsible')}>{item.responsible?.name ?? item.team?.name ?? t('workPage.formerMember')}</MetadataListItem>
        <MetadataListItem label={t('environment.form')}>
          {canReadProcedures(account) ? <Link href={procedureAddress(item.procedureId)}>{item.procedureTitle}</Link> : item.procedureTitle}
        </MetadataListItem>
        <MetadataListItem label={t('environment.field')}>
          {item.fieldLabel === null ? t('environment.fieldGone') : `${item.fieldLabel} (${item.unit})`}
        </MetadataListItem>
        <MetadataListItem label={t('environment.period')}>{t(`environment.every${item.periodUnit}`, { count: item.periodEvery })}</MetadataListItem>
        <MetadataListItem label={t('environment.startsOn')}>{day(item.startsOn)}</MetadataListItem>
        <MetadataListItem label={t('environment.endsOn')}>{item.endsOn ? day(item.endsOn) : t('environment.noEnd')}</MetadataListItem>
        <MetadataListItem label={t('environment.graceDays')}>{item.graceDays}</MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

/** How many periods have which result. A period without a record has a line of its own. */
export function ObligationCounts({ counts }: Pick<ObligationItem, 'counts'>) {
  const { t } = useTranslation();
  const values = {
    Waiting: counts.waiting, Missing: counts.missing, Within: counts.within, Outside: counts.outside, Unjudged: counts.unjudged,
  };
  return (
    <SettingsGroup title={t('environment.counts')}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('environment.total')}>{counts.total}</MetadataListItem>
        {PERIOD_STATES.map((state) => <MetadataListItem key={state} label={t(`environment.states.${state}`)}>{values[state]}</MetadataListItem>)}
      </MetadataList>
    </SettingsGroup>
  );
}
