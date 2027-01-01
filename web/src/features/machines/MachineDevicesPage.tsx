import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { ConnectDialog } from './ConnectDialog';
import { useDeviceChanges, useMachineDevices, type MachineDeviceItem } from './machines';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const ACTION_WIDTH = 220;

type Row = MachineDeviceItem & Record<string, unknown>;

/** Which asset each machine of an outside system is. */
export default function MachineDevicesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data, error } = useMachineDevices({ facilityId: address.id('site'), page: address.page });
  const { change } = useDeviceChanges();
  const [isConnecting, setIsConnecting] = useState(false);
  const canConnect = isAllowedSomewhere(account, 'ManageWorkOrders');
  return (
    <Page
      title={t('nav.machineDevices')}
      actions={canConnect && <Button label={t('machines.connect')} variant="primary" onClick={() => setIsConnecting(true)} />}
    >
      <Text>{t('machines.onlyReads')}</Text>
      <ListFrame
        address={address}
        filters={<SiteFilter address={address} rights={['ViewAssets']} />}
        none={t('machines.noDevices')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('nav.machineDevices')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'key', header: t('machines.key'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ key, sourceSystem }) => (
                <VStack gap={0}>
                  <Text>{key}</Text>
                  <Text type="supporting" color="secondary">{sourceSystem}</Text>
                </VStack>
              ),
            },
            {
              key: 'asset', header: t('requests.asset'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ asset }) => (
                <VStack gap={0}>
                  <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>
                  <Text type="supporting" color="secondary">{asset.code}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isActive }) => (
                <HStack>
                  <Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'machines.inUse' : 'channels.outOfUse')} />
                </HStack>
              ),
            },
            ...(canConnect ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ id, key, version, isActive, facilityId }: Row) => (isAllowedIn(account, 'ManageWorkOrders', facilityId) ? (
                <ConfirmButton
                  label={`${t(isActive ? 'machines.takeOut' : 'machines.takeBack')}: ${key}`}
                  question={t(isActive ? 'machines.takeOutAsk' : 'machines.takeBackAsk')}
                  onConfirm={() => change(id, { version, isActive: !isActive })}
                  isRepeatable
                >
                  {t(isActive ? 'machines.takeOut' : 'machines.takeBack')}
                </ConfirmButton>
              ) : <Text>–</Text>),
            }] : []),
          ]}
        />
      </ListFrame>
      {isConnecting && <ConnectDialog onClose={() => setIsConnecting(false)} />}
    </Page>
  );
}
