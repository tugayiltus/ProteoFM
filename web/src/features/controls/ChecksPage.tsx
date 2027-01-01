import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { Switch } from '@astryxdesign/core/Switch';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { AssignControlDialog } from './AssignControlDialog';
import { CalibrationDialog } from './CalibrationDialog';
import { CertificateDialog } from './CertificateDialog';
import { ControlDialog } from './ControlDialog';
import {
  CONTROL_TYPES, PLAN_STATES, useCalibrations, useCertificates, useControls, useLastControls, VIEWS, type LastControlItem,
} from './controls';
import { Notice } from './labels';
import { CalibrationTable, CertificateTable, ControlTable, LastControlTable } from './tables';

/** Controls, certificates, measurements and last controls, one list at a time. */
export default function ChecksPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [isNew, setIsNew] = useState(false);
  const [assigned, setAssigned] = useState<LastControlItem | null>(null);
  const views = VIEWS.filter((one) => one !== 'lastControls' || isAllowedSomewhere(account, 'ManageWorkOrders'));
  const view = oneOf(views, address.text('view')) ?? 'controls';
  const type = oneOf(CONTROL_TYPES, address.text('type'));
  const state = oneOf(PLAN_STATES, address.text('state'));
  const isMine = address.text('mine') === 'true';
  const isEnding = address.text('ending') === 'true';
  const isOutside = address.text('outside') === 'true';
  const where = { site: address.id('site'), page: address.page };
  const controls = useControls({ ...where, type, state, isMine, isAsked: view === 'controls' });
  const certificates = useCertificates({ ...where, isEnding, isAsked: view === 'certificates' });
  const calibrations = useCalibrations({ ...where, isOutside, isAsked: view === 'measurements' });
  const lastControls = useLastControls({ ...where, isAsked: view === 'lastControls' });
  const { data, error } = { controls, certificates, measurements: calibrations, lastControls }[view];
  const { data: tree, error: treeError } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => (
    kind === 'Facility' && isAllowedIn(account, view === 'lastControls' ? 'ManageWorkOrders' : 'ViewAssets', id)
  ));
  const canManage = isAllowedSomewhere(account, 'ManageAssets');
  // Technicians and planners see work, and they are the ones who may measure.
  const canMeasure = isAllowedSomewhere(account, 'ViewWorkOrders');
  const label = t(`checks.views.${view}`);
  const close = () => setIsNew(false);
  const open = () => setIsNew(true);
  useFocusAfter(isNew || assigned !== null);
  return (
    <Page
      title={t('checks.title')}
      actions={(
        <>
          {view === 'controls' && canManage && <Button label={t('checks.newControl')} variant="primary" onClick={open} />}
          {view === 'certificates' && canManage && <Button label={t('checks.newCertificate')} variant="primary" onClick={open} />}
          {view === 'measurements' && canMeasure && <Button label={t('checks.newMeasurement')} variant="primary" onClick={open} />}
        </>
      )}
    >
      <Notice />
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('checks.view')}
              value={view}
              options={views.map((value) => ({ value, label: t(`checks.views.${value}`) }))}
              // The filters of one list mean nothing to another. Only the site stays.
              onChange={(value) => address.changeAll({ view: value, type: null, state: null, mine: null, ending: null, outside: null })}
            />
            <Selector
              label={t('members.site')}
              value={where.site}
              placeholder={t('members.anySite')}
              options={sites.map((one) => ({ value: one.id, label: sampleName(t, one) }))}
              onChange={(value) => address.change('site', value)}
              hasClear
              hasSearch
            />
            {view === 'controls' && (
              <>
                <Selector
                  label={t('checks.typeLabel')}
                  value={type}
                  placeholder={t('checks.anyType')}
                  options={CONTROL_TYPES.map((value) => ({ value, label: t(`checks.type.${value}`) }))}
                  onChange={(value) => address.change('type', value)}
                  hasClear
                />
                <Selector
                  label={t('requests.status')}
                  value={state}
                  placeholder={t('checks.anyState')}
                  options={PLAN_STATES.map((value) => ({ value, label: t(`checks.planState.${value}`) }))}
                  onChange={(value) => address.change('state', value)}
                  hasClear
                />
                <Switch label={t('checks.mine')} value={isMine} onChange={(value) => address.change('mine', value ? 'true' : null)} />
              </>
            )}
            {view === 'certificates' && (
              <Switch label={t('checks.ending')} value={isEnding} onChange={(value) => address.change('ending', value ? 'true' : null)} />
            )}
            {view === 'measurements' && (
              <Switch label={t('checks.outsideOnly')} value={isOutside} onChange={(value) => address.change('outside', value ? 'true' : null)} />
            )}
          </>
        )}
        none={t(`checks.none.${view}`)}
        error={error ?? treeError}
        data={data}
      >
        {view === 'controls' && <ControlTable label={label} items={controls.data?.items ?? []} />}
        {view === 'certificates' && <CertificateTable label={label} items={certificates.data?.items ?? []} />}
        {view === 'measurements' && <CalibrationTable label={label} items={calibrations.data?.items ?? []} />}
        {view === 'lastControls' && <LastControlTable label={label} items={lastControls.data?.items ?? []} onAssign={setAssigned} />}
      </ListFrame>
      {isNew && view === 'controls' && <ControlDialog onClose={close} />}
      {isNew && view === 'certificates' && <CertificateDialog onClose={close} />}
      {isNew && view === 'measurements' && <CalibrationDialog onClose={close} />}
      {assigned && <AssignControlDialog item={assigned} onClose={() => setAssigned(null)} />}
    </Page>
  );
}
