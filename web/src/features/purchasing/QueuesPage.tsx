import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { usePurchasers } from '../members/members';
import { ChoicesField } from '../vendors/LinkFields';
import { joined, listOf } from '../vendors/choices';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { PurchaseDialog } from './PurchaseDialog';
import { PURCHASING_ADDRESS, QUEUE_KINDS, usePurchaseChanges, usePurchaseQueues, type PurchaseQueue } from './purchasing';

/** One queue. It stays in its site. */
function QueueDialog({ edited, onClose }: { edited: PurchaseQueue | null; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const tree = useLocationTree();
  const [site, setSite] = useState(edited?.facilityId ?? '');
  const people = usePurchasers(site);
  const categories = useAllRequestCategories();
  const { addQueue, changeQueue } = usePurchaseChanges();
  const [isActive, setIsActive] = useState(edited?.isActive ?? true);
  const form = useForm({
    initial: {
      facilityId: edited?.facilityId ?? '', kind: edited?.kind ?? 'General', name: edited?.name ?? '',
      categoryIds: joined(edited?.categoryIds ?? []), memberIds: joined(edited?.memberIds ?? []),
    },
    required: ['facilityId', 'kind', 'name'],
    submit: async (values) => {
      const content = {
        kind: oneOf(QUEUE_KINDS, values.kind) ?? 'General',
        name: values.name.trim(),
        categoryIds: listOf(values.categoryIds),
        // Somebody who may not buy any more would be refused, and the form does not show them.
        memberIds: listOf(values.memberIds).filter((id) => !people.data || people.data.some((member) => member.id === id)),
      };
      await (edited
        ? changeQueue(edited.id, { ...content, isActive, version: edited.version })
        : addQueue({ ...content, facilityId: values.facilityId }));
      onClose();
    },
  });
  const sites = (tree.data ?? []).filter((item) => item.kind === 'Facility' && item.isActive && isAllowedIn(account, 'ApprovePurchases', item.id));
  return (
    <PurchaseDialog
      title={t(edited ? 'purchases.changeQueue' : 'purchases.addQueue')}
      form={{ ...form, isUnsaved: form.isUnsaved || (!form.isPending && isActive !== (edited?.isActive ?? true)) }}
      onClose={onClose}
    >
      <ProblemBanner error={tree.error ?? categories.error ?? people.error} />
      {!edited && (
        <Selector
          {...form.field('facilityId')}
          label={t('members.site')}
          placeholder={t('common.choose')}
          options={sites.map((item) => namedOption(t, item))}
          onChange={(value) => {
            setSite(value);
            form.set('facilityId', value);
            form.set('memberIds', '');
          }}
          hasSearch
        />
      )}
      <TextInput {...form.field('name')} label={t('locations.name')} />
      <Selector
        {...form.field('kind')}
        label={t('purchases.queueKind')}
        options={QUEUE_KINDS.map((value) => ({ value, label: t(`purchases.queueKinds.${value}`) }))}
      />
      <ChoicesField
        label={t('purchases.queueCategories')}
        description={t('purchases.queueCategoriesHelp')}
        placeholder={t('common.choose')}
        options={(categories.data ?? []).filter(({ id, isActive: isUsed }) => isUsed || edited?.categoryIds.includes(id))
          .map(({ id, name }) => ({ value: id, label: name }))}
        field={form.field('categoryIds')}
      />
      <ChoicesField
        label={t('purchases.queueMembers')}
        description={t('purchases.queueMembersHelp')}
        placeholder={t('common.choose')}
        options={(people.data ?? []).map(({ id, displayName }) => ({ value: id, label: displayName }))}
        field={form.field('memberIds')}
      />
      {edited && <CheckboxInput label={t('assets.active')} description={t('purchases.queueActiveHelp')} value={isActive} onChange={setIsActive} />}
    </PurchaseDialog>
  );
}

/** Who buys what. A queue takes the requests of its categories, and its members see them. */
export default function QueuesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = usePurchaseQueues();
  const tree = useLocationTree();
  const [open, setOpen] = useState<PurchaseQueue | 'add' | null>(null);
  useFocusAfter(open !== null);
  const siteOf = (id: string) => tree.data?.find((item) => item.id === id)?.name;
  return (
    <Page title={t('purchases.queues')} actions={<Link href={PURCHASING_ADDRESS}>{t('purchases.requests')}</Link>}>
      <Text color="secondary">{t('purchases.queuesHelp')}</Text>
      <ProblemBanner error={error ?? tree.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('purchases.noQueues')} description={t('purchases.noQueuesHelp')} headingLevel={2} />}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('purchases.queues')}>
          {data.map((queue) => (
            <ListItem
              key={queue.id}
              label={queue.name}
              description={(
                <VStack gap={2}>
                  <Text>{[siteOf(queue.facilityId), t(`purchases.queueKinds.${queue.kind}`)].filter(Boolean).join(' · ')}</Text>
                  <HStack gap={2} wrap="wrap">
                    {queue.isMine && <Badge variant="info" label={t('purchases.mine')} />}
                    {!queue.isActive && <Badge variant="neutral" label={t('locations.inactive')} />}
                  </HStack>
                  <Text color="secondary">{t('purchases.memberCount', { count: queue.memberIds.length })}</Text>
                  {isAllowedIn(account, 'ApprovePurchases', queue.facilityId) && (
                    <HStack><Button label={t('purchases.changeQueueOne', { name: queue.name })} onClick={() => setOpen(queue)} /></HStack>
                  )}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {isAllowedSomewhere(account, 'ApprovePurchases') && <HStack><Button label={t('purchases.addQueue')} onClick={() => setOpen('add')} /></HStack>}
      {open !== null && <QueueDialog edited={open === 'add' ? null : open} onClose={() => setOpen(null)} />}
    </Page>
  );
}
