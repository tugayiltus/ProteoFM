import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { SEVERITIES } from '../findings/findings';
import { useLocationTree } from '../locations/locations';
import { SiteFilter } from '../reports/SiteFilter';
import { IncidentTable } from './IncidentTable';
import { NewIncidentDialog } from './NewIncidentDialog';
import { HANDOVERS_ADDRESS } from './handovers';
import { incidentAddress, INCIDENT_STATES, useIncidents } from './incidents';

const SITE_RIGHTS = ['HandleIncidents'] as const;

/** The incidents of the sites where the person handles them, the newest first. */
export default function IncidentsPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const { data: tree, error: treeError } = useLocationTree();
  const [isRecording, setIsRecording] = useState(false);
  const site = address.id('site');
  const state = oneOf(INCIDENT_STATES, address.text('status'));
  const severity = oneOf(SEVERITIES, address.text('severity'));
  const { data, error } = useIncidents({ site, state, severity, page: address.page });
  const recorded = (id: string | null) => {
    setIsRecording(false);
    if (id) {
      void navigate(incidentAddress(id));
    }
  };
  return (
    <Page
      title={t('incidents.title')}
      actions={(
        <>
          {tree && <Button label={t('incidents.record')} variant="primary" onClick={() => setIsRecording(true)} />}
          <Link href={HANDOVERS_ADDRESS}>{t('handovers.title')}</Link>
        </>
      )}
    >
      <Text color="secondary">{t('incidents.help')}</Text>
      <ProblemBanner error={treeError} />
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('requests.status')}
              value={state}
              placeholder={t('incidents.notClosed')}
              options={INCIDENT_STATES.map((value) => ({ value, label: t(`incidents.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <Selector
              label={t('findings.severity')}
              value={severity}
              placeholder={t('incidents.anySeverity')}
              options={SEVERITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
              onChange={(value) => address.change('severity', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
          </>
        )}
        none={t('incidents.none')}
        error={error}
        data={data}
      >
        <IncidentTable label={t('incidents.title')} incidents={data?.items ?? []} />
      </ListFrame>
      {isRecording && tree && <NewIncidentDialog tree={tree} site={site} onRecorded={recorded} onClose={() => setIsRecording(false)} />}
    </Page>
  );
}
