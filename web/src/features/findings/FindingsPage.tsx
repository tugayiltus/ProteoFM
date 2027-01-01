import { Selector } from '@astryxdesign/core/Selector';
import { Switch } from '@astryxdesign/core/Switch';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, readAll, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { FindingTable } from './FindingTable';
import { FormTable } from './FormTable';
import { FINDING_QUEUES, FORM_QUEUES, SEVERITIES, useFindings, useFormQueue } from './findings';

const FIRST_QUEUE = 'Open';

/** Every program, for the filter. */
function usePrograms(site: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'inspection-programs', 'names', site],
    queryFn: ({ signal }) => readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-programs', {
      params: { path: { orgId }, query: { ...page, ...(site && { facilityId: site }) } }, signal,
    }))),
  });
}

/** What inspections found and what is still missing, one queue at a time. */
export default function FindingsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const formQueue = oneOf(FORM_QUEUES, address.text('queue'));
  const queue = formQueue ? null : oneOf(FINDING_QUEUES, address.text('queue')) ?? FIRST_QUEUE;
  const severity = oneOf(SEVERITIES, address.text('severity'));
  const site = address.id('site');
  const program = address.id('program');
  const isMine = address.text('mine') === 'true';
  const { page } = address;
  const findings = useFindings({ queue, severity, site, program, mine: isMine, page });
  const forms = useFormQueue(formQueue, { site, program, page });
  const { data: tree, error: treeError } = useLocationTree();
  const { data: programs, error: programsError } = usePrograms(site);
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && isAllowedIn(account, 'ViewWorkOrders', id));
  const shown = formQueue ?? queue ?? FIRST_QUEUE;
  const label = t(`findings.queues.${shown}`);
  return (
    <Page title={t('findings.title')}>
      <ProblemBanner error={treeError ?? programsError} />
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('findings.queue')}
              value={shown}
              options={[...FINDING_QUEUES, ...FORM_QUEUES].map((value) => ({ value, label: t(`findings.queues.${value}`) }))}
              onChange={(value) => address.change('queue', value)}
            />
            <Selector
              label={t('members.site')}
              value={site}
              placeholder={t('members.anySite')}
              options={sites.map(({ id, name }) => ({ value: id, label: name }))}
              // A program belongs to one site.
              onChange={(value) => address.changeAll({ site: value, program: null })}
              hasClear
              hasSearch
            />
            <Selector
              label={t('findings.program')}
              value={program}
              placeholder={t('findings.anyProgram')}
              options={(programs ?? []).map(({ id, name, facilityName }) => ({ value: id, label: `${name} (${facilityName})` }))}
              onChange={(value) => address.change('program', value)}
              hasClear
              hasSearch
            />
            {queue && (
              <>
                <Selector
                  label={t('findings.severity')}
                  value={severity}
                  placeholder={t('findings.anySeverity')}
                  options={SEVERITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
                  onChange={(value) => address.change('severity', value)}
                  hasClear
                />
                <Switch label={t('findings.mine')} value={isMine} onChange={(value) => address.change('mine', value ? 'true' : null)} />
              </>
            )}
          </>
        )}
        none={t(formQueue ? 'findings.noForms' : 'findings.none')}
        error={formQueue ? forms.error : findings.error}
        data={formQueue ? forms.data : findings.data}
      >
        {formQueue
          ? <FormTable label={label} items={forms.data?.items ?? []} />
          : <FindingTable label={label} items={findings.data?.items ?? []} />}
      </ListFrame>
    </Page>
  );
}
