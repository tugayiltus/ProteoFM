import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { Upload } from '../files/Upload';
import { DOCUMENT_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { VendorDialog } from './VendorDialog';
import {
  DOCUMENT_KINDS, endState, todayIn, useRefreshVendors, useVendorChanges, useVendorDocuments, type VendorDetails, type VendorDocumentItem,
} from './vendors';

const USUAL_NOTICE = 30;

/** A new paper, or a new end of one that was renewed. */
function DocumentDialog({ vendorId, renewed, onClose }: { vendorId: string; renewed: VendorDocumentItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { addDocument, renewDocument } = useVendorChanges();
  const form = useForm({
    initial: {
      kind: renewed?.kind ?? 'Insurance',
      name: renewed?.name ?? '',
      validUntil: renewed?.validUntil ?? '',
      noticeDays: (renewed?.noticeDays ?? USUAL_NOTICE).toString(),
    },
    required: ['kind', 'name', 'noticeDays'],
    submit: async ({ kind, name, validUntil, noticeDays }) => {
      numbers.check(['noticeDays']);
      // A text that is no day would otherwise pass as a paper without an end.
      numbers.check(['validUntil'], 'invalid');
      const term = { validUntil: validUntil || null, noticeDays: Number(noticeDays) };
      await (renewed
        ? renewDocument(vendorId, renewed.id, { ...term, version: renewed.version })
        : addDocument(vendorId, { kind: oneOf(DOCUMENT_KINDS, kind) ?? 'Other', name: name.trim(), ...term }));
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t(renewed ? 'vendors.renewDocument' : 'vendors.addDocument')}
      subtitle={renewed?.name}
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      {!renewed && (
        <>
          <Selector
            {...form.field('kind')}
            label={t('vendors.documentKind')}
            options={DOCUMENT_KINDS.map((value) => ({ value, label: t(`vendors.documentKinds.${value}`) }))}
          />
          <TextInput {...form.field('name')} label={t('locations.name')} />
        </>
      )}
      <DayInput
        label={t('vendors.validUntil')}
        description={t('vendors.validUntilHelp')}
        input={form.field('validUntil')}
        onEntryErrorChange={numbers.watch('validUntil')}
      />
      <NumberField
        label={t('vendors.noticeDays')}
        description={t('vendors.documentNoticeHelp')}
        field={form.field('noticeDays')}
        numbers={numbers}
        units={t('join.days')}
        isInteger
      />
    </VendorDialog>
  );
}

/** Sends the scan of a paper. A newer scan takes the place of the older one. */
function ScanDialog({ vendorId, document, onClose }: { vendorId: string; document: VendorDocumentItem; onClose: () => void }) {
  const { t } = useTranslation();
  const writeSize = useFileSize();
  const refresh = useRefreshVendors();
  const { addDocumentFile } = useVendorChanges();
  return (
    <EditDialog
      title={t('vendors.addScan')}
      subtitle={document.name}
      error={null}
      isUnsaved={false}
      isSaving={false}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      {document.file && <Text>{t('vendors.scanReplaces')}</Text>}
      <Upload
        label={t('files.choose')}
        help={t('files.help', { size: writeSize(MAX_FILE_SIZE) })}
        accept={DOCUMENT_TYPES}
        send={(file) => addDocumentFile(vendorId, document.id, file)}
      />
    </EditDialog>
  );
}

/** The insurance, the certificates and the other papers. Each one has its own end and its own warning, apart from the contract. */
export function VendorDocuments({ vendor: { id, canEdit } }: { vendor: VendorDetails }) {
  const { t } = useTranslation();
  const { day, timeZone } = useDates();
  const { data, error } = useVendorDocuments(id);
  const { withdrawDocument } = useVendorChanges();
  const [open, setOpen] = useState<{ what: 'renew' | 'scan'; document: VendorDocumentItem } | 'add' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const today = todayIn(timeZone);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('vendors.noDocuments')} headingLevel={2} />}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('vendors.tabs.documents')}>
          {data.map((document) => {
            const { kind, name, validUntil, noticeDays, isExpired, file, version } = document;
            const state = isExpired ? 'over' : endState(validUntil, noticeDays, today);
            return (
              <ListItem
                key={document.id}
                label={name}
                description={(
                  <VStack gap={2}>
                    <Text>{t(`vendors.documentKinds.${kind}`)}</Text>
                    <HStack gap={2} wrap="wrap">
                      <Text>{validUntil === null ? t('vendors.noEnd') : `${t('vendors.validUntil')}: ${day(validUntil)}`}</Text>
                      {state !== 'fine' && (
                        <Badge variant={state === 'over' ? 'error' : 'warning'} label={t(`vendors.documentStates.${state}`)} />
                      )}
                    </HStack>
                    {file ? <FileLink file={file} /> : <Text color="secondary">{t('vendors.noScan')}</Text>}
                    {canEdit && (
                      <HStack gap={2} wrap="wrap">
                        <Button label={t('vendors.renewOne', { name })} onClick={() => setOpen({ what: 'renew', document })} />
                        <Button label={t('vendors.addScanTo', { name })} onClick={() => setOpen({ what: 'scan', document })} />
                        <ConfirmButton
                          label={t('vendors.withdrawOne', { name })}
                          question={t('vendors.withdrawHelp')}
                          onConfirm={() => withdrawDocument(id, document.id, { version })}
                          isRepeatable
                        />
                      </HStack>
                    )}
                  </VStack>
                )}
              />
            );
          })}
        </List>
      )}
      {canEdit && <HStack><Button label={t('vendors.addDocument')} onClick={() => setOpen('add')} /></HStack>}
      {open === 'add' && <DocumentDialog vendorId={id} renewed={null} onClose={close} />}
      {open !== null && open !== 'add' && open.what === 'renew' && <DocumentDialog vendorId={id} renewed={open.document} onClose={close} />}
      {open !== null && open !== 'add' && open.what === 'scan' && <ScanDialog vendorId={id} document={open.document} onClose={close} />}
    </VStack>
  );
}
