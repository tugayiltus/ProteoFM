import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { useSecurityPeople } from './desk';
import { useHandoverSteps } from './handovers';

interface Props {
  tree: LocationItem[];
  /** The site that the person looks at. */
  site: string | null;
  onOffered: (id: string | null) => void;
  onClose: () => void;
}

/** Gives a shift to somebody who handles incidents at the same site. */
export function NewHandoverDialog({ tree, site: firstSite, onOffered, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const account = useSignedIn();
  const { offer, refresh } = useHandoverSteps();
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'HandleIncidents', id));
  const only = sites.length === 1 ? sites[0]?.id : undefined;
  const form = useForm({
    initial: { facilityId: sites.find(({ id }) => id === firstSite)?.id ?? only ?? '', shift: '', toUserId: '', note: '' },
    required: ['facilityId', 'shift', 'toUserId'],
    submit: async ({ facilityId, shift, toUserId, note }) => {
      const handover = await offer({ facilityId, shift: shift.trim(), toUserId, note: note.trim() || null });
      onOffered(handover?.id ?? null);
    },
  });
  const { facilityId: site } = form.values;
  const people = useSecurityPeople(site);
  const receivers = (people.data ?? []).filter(({ userId, handlesIncidents }) => handlesIncidents && userId !== account.user.id);
  return (
    <EditDialog
      title={t('handovers.new')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={people.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('facilityId')}
            label={t('members.site')}
            placeholder={t('common.choose')}
            options={sites.map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => {
              form.set('facilityId', value);
              form.set('toUserId', '');
            }}
            hasSearch
          />
          <TextInput {...form.field('shift')} label={t('handovers.shift')} description={t('handovers.shiftHelp')} />
          {site && (
            <Selector
              {...form.field('toUserId')}
              label={t('handovers.to')}
              description={t('handovers.toHelp')}
              placeholder={t('common.choose')}
              options={receivers.map(({ userId, name }) => ({ value: userId, label: name }))}
              hasSearch
            />
          )}
          {people.data && receivers.length === 0 && (
            <FieldStatus type="warning" variant="detached" message={t('handovers.nobody')} />
          )}
          <TextArea {...form.field('note')} label={t('handovers.note')} description={t('handovers.noteHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
