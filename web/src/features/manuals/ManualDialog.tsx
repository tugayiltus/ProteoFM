import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { useOrgId } from '../assets/assets';
import { numberInput, refused, useWrongEntries } from '../maintenance/schedule';
import { limited } from '../procedures/textLimits';
import { VendorDialog } from '../vendors/VendorDialog';
import { manualAddress, manualLabel, MANUALS_ADDRESS, useRefreshManuals, useSendManual, type ManualItem } from './manuals';

/** The longest title, manufacturer, model and edition that the server takes, in characters. */
const LONGEST_NAME = 200;

/** Adds a manual, or the next edition of one. The edition before it stays and ends when the next one starts. */
export function ManualDialog({ before: shown, onClose }: { before?: ManualItem; onClose: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshManuals();
  const send = useSendManual();
  const wrong = useWrongEntries();
  // A second try has to be the same request, also when the page behind has been read again.
  const [before] = useState(shown);
  const form = useForm({
    initial: { title: before?.title ?? '', manufacturer: '', model: '', edition: '', startsOn: '', endsOn: '', pageCount: '' },
    required: ['title', ...(before ? [] : ['manufacturer', 'model'] as const), 'edition', 'startsOn'],
    submit: async (values) => {
      const names = wrong.names();
      if (names.length > 0) {
        throw refused(Object.fromEntries(names.map((name) => [name, ['invalid']])));
      }

      const terms = {
        title: values.title.trim(), edition: values.edition.trim(), startsOn: values.startsOn, endsOn: values.endsOn || null,
        pageCount: values.pageCount === '' ? null : Number(values.pageCount),
      };
      if (before) {
        const { id, version } = before;
        const body = { version, ...terms };
        const next = await send(['manual', orgId, id, 'edition', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/manuals/{id}/editions', { params: { path: { orgId, id } }, body, headers }))
        ));
        onClose();
        // A repeated change answers without its record. This page shows the new edition in its list then.
        if (next) {
          void navigate(manualAddress(next.id));
        }

        return;
      }

      const body = { manufacturer: values.manufacturer.trim(), model: values.model.trim(), ...terms };
      const created = await send(['manual', orgId, 'new', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/manuals', { params: { path: { orgId } }, body, headers }))
      ));
      onClose();
      void navigate(created ? manualAddress(created.id) : MANUALS_ADDRESS);
    },
  });
  const { field, set } = form;
  return (
    <VendorDialog
      title={t(before ? 'manuals.next' : 'manuals.new')}
      subtitle={before && manualLabel(before)}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      <Text>{t(before ? 'manuals.nextHelp' : 'manuals.newHelp')}</Text>
      <TextInput {...limited(field('title'), LONGEST_NAME)} label={t('manuals.name')} />
      {!before && (
        <>
          <TextInput {...limited(field('manufacturer'), LONGEST_NAME)} label={t('assets.brand')} description={t('manuals.exactHelp')} />
          <TextInput {...limited(field('model'), LONGEST_NAME)} label={t('assets.model')} description={t('manuals.exactHelp')} />
        </>
      )}
      <TextInput {...limited(field('edition'), LONGEST_NAME)} label={t('manuals.edition')} description={t('manuals.editionHelp')} />
      <DayInput label={t('manuals.startsOn')} input={field('startsOn')} onEntryErrorChange={wrong.watch('startsOn')} />
      <DayInput
        label={t('manuals.endsOn')}
        description={t('manuals.endsOnHelp')}
        input={field('endsOn')}
        onEntryErrorChange={wrong.watch('endsOn')}
      />
      <NumberInput {...numberInput({ field, set, watch: wrong.watch, name: 'pageCount' })} label={t('manuals.pageCount')} />
    </VendorDialog>
  );
}
