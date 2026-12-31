import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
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
import { useVisitorSteps } from './visitors';

interface Props {
  tree: LocationItem[];
  /** The site that the person looks at. */
  site: string | null;
  onSaved: () => void;
  onClose: () => void;
}

/** Writes down that a visitor came. The page asks for a name and for the host, and for nothing else. */
export function NewVisitorDialog({ tree, site: firstSite, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const account = useSignedIn();
  const { signIn, refresh } = useVisitorSteps();
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageVisitors', id));
  const only = sites.length === 1 ? sites[0]?.id : undefined;
  const form = useForm({
    initial: { facilityId: sites.find(({ id }) => id === firstSite)?.id ?? only ?? '', name: '', hostUserId: '' },
    required: ['facilityId', 'name'],
    submit: async ({ facilityId, name, hostUserId }) => {
      await signIn({ facilityId, name: name.trim(), hostUserId: hostUserId || null });
      onSaved();
    },
  });
  const { facilityId: site } = form.values;
  const people = useSecurityPeople(site);
  return (
    <EditDialog
      title={t('visitors.new')}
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
              form.set('hostUserId', '');
            }}
            hasSearch
          />
          <TextInput {...form.field('name')} label={t('visitors.name')} description={t('visitors.nameHelp')} />
          {site && (
            <Selector
              {...form.field('hostUserId')}
              label={t('visitors.host')}
              description={t('visitors.hostHelp')}
              placeholder={t('visitors.noHost')}
              options={(people.data ?? []).map(({ userId, name }) => ({ value: userId, label: name }))}
              onChange={(value) => form.set('hostUserId', value ?? '')}
              hasClear
              hasSearch
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
