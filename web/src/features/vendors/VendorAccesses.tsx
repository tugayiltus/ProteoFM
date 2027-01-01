import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { clockTime } from '../../shell/zonedTime';
import { ChoicesField } from './LinkFields';
import { MomentField, VendorDialog } from './VendorDialog';
import { joined, listOf } from './choices';
import { useMoment } from './useMoment';
import {
  useOpenJobsOfVendor, useRefreshVendors, useVendorAccesses, useVendorChanges, type VendorAccessItem, type VendorDetails,
} from './vendors';

const STATE_COLORS = { Invited: 'info', Active: 'success', Ended: 'neutral' } as const;

const nameOf = ({ name, email }: VendorAccessItem) => name ?? email ?? '–';

/** A form keeps text only, so a mark is this text or nothing. */
const ON = 'on';

/** Invites a person for some jobs, for the orders or for both, and for a limited time. */
function AccessDialog({ vendorId, edited, onClose }: { vendorId: string; edited: VendorAccessItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const moment = useMoment(timeZone);
  const { invite, changeAccess } = useVendorChanges();
  const jobs = useOpenJobsOfVendor(vendorId);
  const [start] = useState(() => (edited ? clockTime(edited.validUntil, timeZone) : ''));
  const form = useForm({
    initial: { email: edited?.email ?? '', validUntil: start, jobIds: joined(edited?.jobIds ?? []), opensOrders: edited?.opensOrders ? ON : '' },
    required: (values) => [
      ...(edited ? [] : ['email' as const]), 'validUntil', ...(values.opensOrders === ON ? [] : ['jobIds' as const]),
    ],
    submit: async (values) => {
      const validUntil = moment.instantOf('validUntil', values.validUntil, edited ? { clock: start, instant: edited.validUntil } : undefined);
      const open = new Set((jobs.data ?? []).map(({ id }) => id));
      const jobIds = listOf(values.jobIds).filter((id) => !jobs.data || open.has(id));
      const opensOrders = values.opensOrders === ON;
      await (edited
        ? changeAccess(vendorId, edited.id, { validUntil, jobIds, opensOrders, version: edited.version })
        : invite(vendorId, { email: values.email.trim(), validUntil, jobIds, opensOrders }));
      onClose();
    },
  });
  return (
    <VendorDialog
      title={edited?.state === 'Ended' ? t('vendors.reopenOne', { name: nameOf(edited) }) : t(edited ? 'vendors.changeAccess' : 'vendors.invite')}
      subtitle={edited ? nameOf(edited) : undefined}
      {...(!edited && { saveLabel: t('vendors.invite') })}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <ProblemBanner error={jobs.error} />
      {jobs.data?.length === 0 && <Text color="secondary">{t('vendors.noOpenJobs')}</Text>}
      {!edited && <TextInput {...form.field('email')} label={t('vendors.contactEmail')} description={t('vendors.inviteHelp')} type="email" />}
      <MomentField label={t('vendors.accessUntil')} field={form.field('validUntil')} moment={moment} />
      <CheckboxInput
        label={t('vendors.opensOrders')}
        description={t('vendors.opensOrdersHelp')}
        value={form.values.opensOrders === ON}
        onChange={(isOn) => form.set('opensOrders', isOn ? ON : '')}
      />
      <ChoicesField
        label={t('vendors.accessJobs')}
        description={t('vendors.accessJobsHelp')}
        placeholder={t('common.choose')}
        options={(jobs.data ?? []).map(({ id, number, title }) => ({ value: id, label: title ? `${number} · ${title}` : number }))}
        field={form.field('jobIds')}
      />
    </VendorDialog>
  );
}

function Actions({ vendorId, access, onChange }: { vendorId: string; access: VendorAccessItem; onChange: () => void }) {
  const { t } = useTranslation();
  const { endAccess, resend } = useVendorChanges();
  const { id, state, version } = access;
  const name = nameOf(access);
  const again = useMutation({ mutationFn: () => resend(vendorId, id, { version }) });
  // Only a person who has joined can come back. An invitation that has ended needs a new one.
  const canChange = state !== 'Ended' || access.name !== null;
  return (
    <VStack gap={2}>
      <ProblemBanner error={again.error} />
      <Unconfirmed error={again.error} />
      {again.isSuccess && <Done text={t('vendors.sentAgain')} />}
      <HStack gap={2} wrap="wrap">
        {canChange && <Button label={t(state === 'Ended' ? 'vendors.reopenOne' : 'vendors.changeOne', { name })} onClick={onChange} />}
        {state === 'Invited' && <Button label={t('vendors.resendTo', { name })} isLoading={again.isPending} onClick={() => again.mutate()} />}
        {state !== 'Ended' && (
          <ConfirmButton
            label={t('vendors.endOne', { name })}
            question={t('vendors.endAccessHelp')}
            onConfirm={() => endAccess(vendorId, id, { version })}
            isRepeatable
          />
        )}
      </HStack>
    </VStack>
  );
}

/** The people of the vendor. Each one sees only the jobs of the own access, and the orders when it opens them, and only until it ends. */
export function VendorAccesses({ vendor: { id, canEdit, isActive } }: { vendor: VendorDetails }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { data, error } = useVendorAccesses(id);
  const [open, setOpen] = useState<VendorAccessItem | 'invite' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('vendors.noAccesses')} description={t('vendors.noAccessesHelp')} headingLevel={2} />}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('vendors.tabs.access')}>
          {data.map((access) => (
            <ListItem
              key={access.id}
              label={nameOf(access)}
              description={(
                <VStack gap={2}>
                  {access.name && access.email && <Text>{access.email}</Text>}
                  <HStack gap={2} wrap="wrap">
                    <Badge variant={STATE_COLORS[access.state]} label={t(`vendors.accessStates.${access.state}`)} />
                    <Text>{`${t('vendors.accessUntil')}: ${dateTime(access.validUntil)}`}</Text>
                  </HStack>
                  <Text>{t('vendors.jobCount', { count: access.jobIds.length })}</Text>
                  {access.opensOrders && <Text>{t('vendors.opensOrders')}</Text>}
                  {canEdit && <Actions vendorId={id} access={access} onChange={() => setOpen(access)} />}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {canEdit && isActive && <HStack><Button label={t('vendors.invite')} onClick={() => setOpen('invite')} /></HStack>}
      {open !== null && <AccessDialog vendorId={id} edited={open === 'invite' ? null : open} onClose={close} />}
    </VStack>
  );
}
