import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ApiError } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import {
  countBelow, locationAddress, LOCATIONS_ADDRESS, placesForCopy, useCopy, useLocationTree, useRefresh, type LocationDetails,
} from './locations';

/** The refusals that belong to one field, although the server names no field for them. */
const FIELD_OF: Record<string, string> = {
  'location.code_taken': 'code', 'location.inactive': 'parentId', 'location.parent_kind': 'parentId',
};

function besideItsField(error: unknown) {
  const field = error instanceof ApiError ? FIELD_OF[error.code] : undefined;
  return error instanceof ApiError && field
    ? new ApiError(error.status, error.code, { [field]: [error.code] }, error.retryAfter, { cause: error })
    : error;
}

function CopyDialog({ location, onClose }: { location: LocationDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const navigate = useNavigate();
  const account = useSignedIn();
  const refresh = useRefresh();
  const copy = useCopy(location);
  const { data: items, error } = useLocationTree();
  const isSite = location.kind === 'Facility';
  const form = useForm({
    // Above an inactive location there can be an inactive one, so the person chooses the place.
    initial: { name: location.name, code: '', parentId: location.isActive && !isSite ? location.parentId ?? '' : '' },
    required: isSite ? ['name', 'code'] : ['name', 'code', 'parentId'],
    submit: async ({ name, code, parentId }) => {
      try {
        const id = await copy({ parentId: parentId || null, code: code.trim(), name: name.trim() });
        await navigate(id ? locationAddress(id) : LOCATIONS_ADDRESS);
      } catch (refusal) {
        throw besideItsField(refusal);
      }
    },
  });
  return (
    <EditDialog
      title={t('locations.copyTitle')}
      subtitle={`${location.code} · ${location.name}`}
      error={form.error ?? error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('locations.copy')}
      {...(items && { form: formId })}
      onReload={() => void refresh()}
      isKept
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {!items && !error && <Spinner label={t('common.loading')} />}
      {items && (
        <form id={formId} {...form.formProps}>
          <VStack gap={4}>
            <Text>{t('locations.copyBelow', { count: countBelow(items, location.id) })}</Text>
            <TextInput {...form.field('name')} label={t('locations.name')} />
            <TextInput {...form.field('code')} label={t('locations.code')} description={t('locations.copyHelp')} hasAutoCorrect={false} />
            {!isSite && (
              <Selector
                {...form.field('parentId')}
                label={t('locations.parent')}
                options={placesForCopy(items, location.kind, (site) => isAllowedIn(account, 'ManageLocations', site))}
                hasSearch
              />
            )}
          </VStack>
        </form>
      )}
    </EditDialog>
  );
}

/** Copies a location with everything below it, and opens the copy. */
export function CopyLocation({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  return (
    <>
      <Button label={t('locations.copyTitle')} onClick={() => setIsOpen(true)} />
      {isOpen && <CopyDialog location={location} onClose={() => setIsOpen(false)} />}
    </>
  );
}
