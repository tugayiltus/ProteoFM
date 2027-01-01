import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { IncidentTable } from './IncidentTable';
import { WRITTEN } from './desk';
import { HANDOVER_COLORS, HANDOVERS_ADDRESS, useHandover, useHandoverSteps, type HandoverDetails } from './handovers';

/** Takes the shift over, or takes the offer back. Both stand under the list, so that nobody accepts what is not in sight. */
function Steps({ handover: { id, incidents, canAccept, canWithdraw } }: { handover: HandoverDetails }) {
  const { t } = useTranslation();
  const { accept, withdraw, refresh } = useHandoverSteps();
  const acceptance = useMutation({
    mutationFn: () => accept(id, incidents.map((incident) => incident.id)),
    // When another incident is open by now, the list has to show it before the next try.
    onError: () => refresh(),
  });
  return (
    <SettingsGroup title={t('handovers.decide')} help={t(canAccept ? 'handovers.acceptHelp' : 'handovers.waitsHelp')}>
      <ProblemBanner error={acceptance.error} />
      <Unconfirmed error={acceptance.error} />
      {canAccept && (
        <HStack>
          <Button
            label={t('handovers.accept', { count: incidents.length })}
            variant="primary"
            isLoading={acceptance.isPending}
            onClick={() => acceptance.mutate()}
          />
        </HStack>
      )}
      {canWithdraw && (
        <ConfirmButton label={t('handovers.withdraw')} question={t('handovers.withdrawQuestion')} onConfirm={() => withdraw(id)} isRepeatable />
      )}
    </SettingsGroup>
  );
}

function Handover({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = useHandover(id);
  const canAct = data !== undefined && (data.canAccept || data.canWithdraw);
  useFocusAfter(canAct);
  const time = (instant: string) => data && `${dateTimeIn(data.item.timeZone, instant)} (${data.item.timeZone})`;
  return (
    <Page
      title={data ? t('handovers.name', { shift: data.item.shift }) : t('handovers.one')}
      actions={<Link href={HANDOVERS_ADDRESS}>{t('handovers.all')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <DetailColumns
            facts={(
              <SettingsGroup title={t('handovers.one')}>
                <HStack><Badge variant={HANDOVER_COLORS[data.item.state]} label={t(`handovers.states.${data.item.state}`)} /></HStack>
                <MetadataList label={HALF_FOR_LABELS}>
                  <MetadataListItem label={t('members.site')}>{data.item.facilityName}</MetadataListItem>
                  <MetadataListItem label={t('handovers.from')}>{data.item.fromName ?? t('workPage.formerMember')}</MetadataListItem>
                  <MetadataListItem label={t('handovers.to')}>{data.item.toName ?? t('workPage.formerMember')}</MetadataListItem>
                  <MetadataListItem label={t('handovers.givenAt')}>{time(data.item.createdAt)}</MetadataListItem>
                  {data.item.acceptedAt && <MetadataListItem label={t('handovers.acceptedAt')}>{time(data.item.acceptedAt)}</MetadataListItem>}
                </MetadataList>
                {data.note && <Text style={WRITTEN}>{data.note}</Text>}
              </SettingsGroup>
            )}
          >
            <VStack gap={3}>
              <Heading level={3} accessibilityLevel={2}>{t('handovers.incidents')}</Heading>
              {data.incidents.length === 0 && <Text color="secondary">{t('handovers.noIncidents')}</Text>}
              {data.incidents.length > 0 && <IncidentTable label={t('handovers.incidents')} incidents={data.incidents} />}
            </VStack>
            {canAct && <Steps handover={data} />}
          </DetailColumns>
        </VStack>
      )}
    </Page>
  );
}

/** One handover with every incident that goes over with the shift. */
export default function HandoverPage() {
  const { id = '' } = useParams();
  return <Handover key={id} id={id} />;
}
