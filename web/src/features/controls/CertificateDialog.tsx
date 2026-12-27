import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { useOrgId } from '../assets/assets';
import { refused, useWrongEntries } from '../maintenance/schedule';
import { AssetChoice, type Target } from './AssetChoice';
import { useRefreshChecks, useSendCheck, type CertificateItem } from './controls';

type Props = { onClose: () => void } & ({ certificate: CertificateItem; target?: undefined } | {
  certificate?: undefined;
  /** The asset, where it is known already. */
  target?: Target | undefined;
});

/** Adds a certificate, or a new version of one. The versions before it stay. */
export function CertificateDialog({ certificate: shown, target: known, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const send = useSendCheck();
  // A second try has to be the same request, also when the page behind has been read again.
  const [certificate] = useState(shown);
  const [target, setTarget] = useState<Target>(known ?? { site: '', asset: null });
  const wrong = useWrongEntries();
  const newest = certificate?.versions[0];
  const form = useForm({
    initial: { assetId: target.asset?.id ?? '', name: '', documentNumber: '', issuer: newest?.issuer ?? '', validFrom: '', validUntil: '' },
    required: [...(certificate ? [] : ['assetId', 'name'] as const), 'documentNumber', 'issuer', 'validFrom', 'validUntil'],
    submit: async ({ assetId, name, documentNumber, issuer, validFrom, validUntil }) => {
      const names = wrong.names();
      if (names.length > 0) {
        throw refused(Object.fromEntries(names.map((one) => [one, ['invalid']])));
      }

      const terms = { documentNumber: documentNumber.trim(), issuer: issuer.trim(), validFrom, validUntil };
      if (certificate) {
        const { id, version } = certificate;
        const body = { version, terms };
        await send([orgId, id, 'certificate', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/certificates/{id}/renew', { params: { path: { orgId, id } }, body, headers }))
        ));
      } else {
        const body = { assetId, name: name.trim(), terms };
        await send([orgId, 'certificate', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/certificates', { params: { path: { orgId } }, body, headers }))
        ));
      }

      onClose();
    },
  });
  const { field } = form;
  const subtitle = certificate?.name ?? known?.asset?.label;
  return (
    <EditDialog
      title={t(certificate ? 'checks.renew' : 'checks.newCertificate')}
      {...(subtitle && { subtitle })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t(certificate ? 'checks.renewHelp' : 'checks.fileLater')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!certificate && !known && (
            <AssetChoice
              value={target}
              onChange={(next) => {
                setTarget(next);
                form.set('assetId', next.asset?.id ?? '');
              }}
              permission="ManageAssets"
              status={field('assetId').status}
            />
          )}
          {!certificate && <TextInput {...field('name')} label={t('checks.certificateName')} description={t('checks.certificateNameHelp')} />}
          <TextInput {...field('documentNumber')} label={t('checks.documentNumber')} />
          <TextInput {...field('issuer')} label={t('checks.issuer')} />
          <DayInput label={t('checks.validFrom')} input={field('validFrom')} onEntryErrorChange={wrong.watch('validFrom')} />
          <DayInput label={t('checks.validUntil')} input={field('validUntil')} onEntryErrorChange={wrong.watch('validUntil')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
