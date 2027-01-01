import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { SiteFilter } from '../reports/SiteFilter';
import { NewVisitorDialog } from './NewVisitorDialog';
import { useVisitors, useVisitorSteps, type VisitorItem } from './visitors';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 180;
const CELL_WIDTH = 150;
const ACTION_WIDTH = 200;
const SITE_RIGHTS = ['ManageVisitors'] as const;
const PRESENCE = ['present', 'left'] as const;

/** The time at which a visitor left, or the button for it. */
function Leaving({ visitor: { id, name, leftAt, timeZone } }: { visitor: VisitorItem }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { signOut } = useVisitorSteps();
  const leaving = useMutation({ mutationFn: () => signOut(id) });
  useFocusAfter(leftAt === null);
  return leftAt ? <Text>{dateTimeIn(timeZone, leftAt)}</Text> : (
    <VStack gap={1}>
      <ProblemBanner error={leaving.error} />
      <Unconfirmed error={leaving.error} />
      <HStack>
        <Button
          label={t('visitors.leaves')}
          aria-label={t('visitors.leavesNow', { name })}
          size="sm"
          isLoading={leaving.isPending}
          onClick={() => leaving.mutate()}
        />
      </HStack>
    </VStack>
  );
}

/** Who came to a site and who is still there. */
export default function VisitorsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data: tree, error: treeError } = useLocationTree();
  const { remove } = useVisitorSteps();
  const [isSigningIn, setIsSigningIn] = useState(false);
  const [hasSaved, setHasSaved] = useState(false);
  const site = address.id('site');
  const presence = oneOf(PRESENCE, address.text('presence'));
  const { data, error } = useVisitors({ site, present: presence && presence === 'present', page: address.page });
  // A row that leaves the list takes its button with it.
  useFocusAfter((data?.total ?? 0) > 0);
  const canRemove = isAllowed(account, 'ManagePersonalData');
  return (
    <Page
      title={t('visitors.title')}
      actions={tree && (
        <Button
          label={t('visitors.new')}
          variant="primary"
          onClick={() => {
            setHasSaved(false);
            setIsSigningIn(true);
          }}
        />
      )}
    >
      <Text color="secondary">{t('visitors.help')}</Text>
      {hasSaved && <Done text={t('common.saved')} />}
      <ProblemBanner error={treeError} />
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('cleaningRounds.show')}
              value={presence}
              placeholder={t('visitors.all')}
              options={PRESENCE.map((value) => ({ value, label: t(`visitors.${value}`) }))}
              onChange={(value) => address.change('presence', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
          </>
        )}
        none={t('visitors.none')}
        error={error}
        data={data}
      >
        <Table<VisitorItem & Record<string, unknown>>
          aria-label={t('visitors.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'name', header: t('visitors.name'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ name, facilityName }) => (
                <VStack gap={0}>
                  <Text>{name}</Text>
                  <Text type="supporting" color="secondary">{facilityName}</Text>
                </VStack>
              ),
            },
            {
              key: 'hostName', header: t('visitors.host'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ hostName }) => <Text>{hostName ?? '–'}</Text>,
            },
            {
              key: 'arrivedAt', header: t('visitors.arrivedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ arrivedAt, timeZone }) => <Text>{dateTimeIn(timeZone, arrivedAt)}</Text>,
            },
            {
              key: 'leftAt', header: t('visitors.leftAt'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: (visitor) => <Leaving visitor={visitor} />,
            },
            {
              key: 'clearAt', header: t('visitors.clearAt'), width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ id, name, clearAt, timeZone }) => (
                <VStack gap={1}>
                  <Text>{dateTimeIn(timeZone, clearAt)}</Text>
                  {canRemove && <ConfirmButton label={t('files.delete', { name })} question={t('visitors.removeQuestion')} onConfirm={() => remove(id)} />}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
      {isSigningIn && tree && (
        <NewVisitorDialog
          tree={tree}
          site={site}
          onSaved={() => {
            setHasSaved(true);
            setIsSigningIn(false);
          }}
          onClose={() => setIsSigningIn(false)}
        />
      )}
    </Page>
  );
}
