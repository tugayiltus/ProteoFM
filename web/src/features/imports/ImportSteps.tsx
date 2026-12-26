import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { FileInput } from '@astryxdesign/core/FileInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { saveFile } from '../../shell/saveFile';
import { useLocationTree, useOrgId } from '../locations/locations';
import { ColumnFields } from './ColumnFields';
import { ImportPreview } from './ImportPreview';
import { ImportResult } from './ImportResult';
import { columnsOf, errorsAfter, missingFields, type Choices, type Column, type ColumnErrors } from './columns';
import {
  applyImport, fieldLabel, KINDS, LARGEST_IMPORT, openFile, previewImport, useTemplate, type ImportDetails, type ImportKind,
} from './imports';

const ACCEPTED = '.csv,text/csv';
/** Without a network a change would wait in silence and start by itself later. Here it fails at once, with a message. */
const NOW = 'always';

const ROW_PREFIX = 'rows.';

const isKind = (value: string): value is ImportKind => KINDS.some((kind) => kind === value);

/** The row that the server could not read. The headers are row 0. */
function brokenRow(error: Error | null): number | undefined {
  const name = error instanceof ApiError ? Object.keys(error.fields).find((key) => key.startsWith(ROW_PREFIX)) : undefined;
  return name === undefined ? undefined : Number(name.slice(ROW_PREFIX.length));
}

/** One import from the choice of the file to the result. Every change before the end needs a new preview. */
export function ImportSteps({ onStartAgain }: { onStartAgain: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const tree = useLocationTree();
  const [kind, setKind] = useState<ImportKind | null>(null);
  const [chosenSite, setChosenSite] = useState<string | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [choices, setChoices] = useState<Choices>(new Map());
  const [errors, setErrors] = useState<ColumnErrors>({});
  const columnGroup = useRef<HTMLDivElement>(null);
  const template = useTemplate(kind);
  const opening = useMutation({ mutationFn: openFile, networkMode: NOW });
  const preview = useMutation({
    networkMode: NOW,
    // The key belongs to the preview, so that each try to apply it is the same request.
    mutationFn: async (input: Parameters<typeof previewImport>[1]) => ({ details: await previewImport(orgId, input), key: crypto.randomUUID() }),
    onError: (error) => {
      if (error instanceof ApiError && error.code === 'import.mapping') {
        setErrors(error.fields);
      }
    },
  });
  const apply = useMutation({
    networkMode: NOW,
    mutationFn: ({ details, key }: { details: ImportDetails; key: string }) => applyImport(orgId, details, key),
    // Lists and trees that were read before do not know the new records.
    onSuccess: () => { void client.invalidateQueries({ queryKey: ['orgs', orgId] }); },
  });

  // Only a refused mapping moves the focus. A person who corrects one column must not be taken to the next one.
  useEffect(() => {
    if (preview.error) {
      columnGroup.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [preview.error]);

  const applied = apply.data ?? (preview.data?.details.status === 'Applied' ? { details: preview.data.details, isEarlier: true } : undefined);
  if (applied) {
    return <ImportResult {...applied} onStartAgain={onStartAgain} />;
  }

  const sites = (tree.data ?? []).filter((place) => place.kind === 'Facility' && place.isActive);
  if (tree.data && sites.length === 0) {
    return (
      <EmptyState
        title={t('imports.noSites')}
        description={t('imports.noSitesHelp')}
        headingLevel={2}
        actions={<Button label={t('nav.locations')} href="/locations" />}
      />
    );
  }

  const site = chosenSite ?? (sites.length === 1 ? sites[0]?.id : undefined) ?? null;
  const headers = file && opening.data?.headers;
  const fields = template.data?.fields;
  const columns = headers && fields ? columnsOf(headers, fields, choices, errors) : [];
  const missing = missingFields(errors, columns);
  const isBusy = preview.isPending || apply.isPending;
  const discard = () => {
    preview.reset();
    apply.reset();
  };
  const startOver = () => {
    discard();
    setErrors({});
  };
  const chooseKind = (value: string) => {
    if (isKind(value)) {
      startOver();
      setChoices(new Map());
      setKind(value);
    }
  };
  const chooseFile = (value: File | File[] | null) => {
    const next = Array.isArray(value) ? value[0] ?? null : value;
    startOver();
    setChoices(new Map());
    setFile(next);
    opening.reset();
    if (next) {
      opening.mutate(next);
    }
  };
  const chooseField = (column: Column, field: string | null) => {
    discard();
    setChoices(new Map(choices).set(column.header, field));
    setErrors(errorsAfter(errors, column));
  };
  const check = () => {
    if (!kind || !site || !opening.data) {
      return;
    }

    startOver();
    preview.mutate({
      kind,
      facilityId: site,
      file: opening.data.content,
      choices: columns.flatMap(({ header, field }) => (field === undefined ? [] : [{ header, field }])),
    });
  };
  const row = brokenRow(opening.error ?? preview.error);
  const isReady = kind !== null && site !== null && headers && fields;
  return (
    <VStack gap={6}>
      <UnsavedChanges isUnsaved={file !== null} />
      <ProblemBanner error={tree.error} />
      {!tree.data && !tree.error && <Spinner label={t('common.loading')} />}
      {tree.data && (
        <SettingsGroup title={t('imports.what')} help={t('imports.whatHelp')}>
          <Selector
            label={t('imports.kind')}
            value={kind ?? ''}
            placeholder={t('common.choose')}
            options={KINDS.map((value) => ({ value, label: t(`imports.${value}`) }))}
            onChange={chooseKind}
            isDisabled={isBusy}
          />
          <Selector
            label={t('members.site')}
            value={site ?? ''}
            placeholder={t('common.choose')}
            options={sites.map((item) => namedOption(t, item))}
            onChange={(value) => {
              startOver();
              setChosenSite(value);
            }}
            isDisabled={isBusy}
            hasSearch
          />
          <ProblemBanner error={template.error} />
          {kind && (
            <HStack>
              <Button
                label={t('imports.downloadTemplate')}
                isDisabled={!template.data}
                isLoading={template.isLoading}
                onClick={() => template.data && saveFile(template.data.file, `${kind}.csv`)}
              />
            </HStack>
          )}
        </SettingsGroup>
      )}
      {tree.data && (
        <SettingsGroup title={t('imports.file')} help={t('imports.fileHelp')}>
          <FileInput
            label={t('imports.chooseFile')}
            description={t('imports.limits')}
            accept={ACCEPTED}
            maxSize={LARGEST_IMPORT}
            value={file}
            onChange={chooseFile}
            isDisabled={isBusy}
          />
          <ProblemBanner error={opening.error} />
        </SettingsGroup>
      )}
      {isReady && (
        <SettingsGroup title={t('imports.columns')} help={t('imports.columnsHelp')}>
          <VStack gap={4} ref={columnGroup}>
            <ColumnFields columns={columns} fields={fields} isDisabled={isBusy} onChoose={chooseField} />
          </VStack>
          {missing.length > 0 && (
            <Banner
              role="alert"
              status="error"
              container="card"
              title={t('imports.missing', { fields: missing.map((field) => fieldLabel(t, field)).join(', ') })}
            />
          )}
          <ProblemBanner error={preview.error} />
          <HStack>
            <Button label={t('imports.check')} isLoading={preview.isPending} isDisabled={apply.isPending} onClick={check} />
          </HStack>
        </SettingsGroup>
      )}
      {row !== undefined && (
        <Banner role="alert" status="error" container="card" title={row === 0 ? t('imports.brokenHeaders') : t('imports.brokenRow', { row })} />
      )}
      {preview.data && (
        <ImportPreview
          key={preview.data.key}
          details={preview.data.details}
          error={apply.error}
          isApplying={apply.isPending}
          onApply={() => apply.mutate(preview.data)}
          onCheckAgain={check}
        />
      )}
    </VStack>
  );
}
