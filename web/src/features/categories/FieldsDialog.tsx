import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { Fragment, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useSignedIn } from '../../shell/useSignedIn';
import { FieldEditor, type FieldErrors, type FieldPart } from './FieldEditor';
import { inputsOf, newRow, optionsOf, rowOf, type FieldRow } from './attributes';
import { useRefreshCategories, type CategoryItem } from './categories';

const PARTS: readonly FieldPart[] = ['label', 'unit', 'options'];

type Errors = Readonly<Record<string, FieldErrors>>;

/** What is missing, by the id of the field. */
const missingIn = (rows: readonly FieldRow[]): Errors => Object.fromEntries(rows.flatMap((row) => {
  const errors: FieldErrors = {
    ...(row.label.trim() === '' && { label: 'required' }),
    ...(row.type === 'Choice' && optionsOf(row).length === 0 && { options: 'required' }),
  };
  return Object.keys(errors).length > 0 ? [[row.id, errors]] : [];
}));

/** The server names a field by its position in the list that was sent. */
const refusedIn = (rows: readonly FieldRow[], { fields }: ApiError): Errors => Object.fromEntries(rows.map((row, index) => [
  row.id,
  Object.fromEntries(PARTS.flatMap((part) => {
    const code = fields[`attributes[${index}].${part}`]?.[0];
    return code === undefined ? [] : [[part, code === 'required' || code === 'too_long' ? code : 'invalid']];
  })),
]));

/** The fields that the assets of a category have, saved in one step. */
export function FieldsDialog({ category, onClose }: { category: CategoryItem; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshCategories();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(category);
  const [first] = useState(() => start.attributes.filter(({ isActive }) => isActive).map(rowOf));
  const [rows, setRows] = useState<readonly FieldRow[]>(first);
  const [errors, setErrors] = useState<Errors>({});
  const [refusals, setRefusals] = useState(0);
  const [removals, setRemovals] = useState(0);
  const list = useRef<HTMLDivElement>(null);
  const add = useRef<HTMLButtonElement>(null);
  const save = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/orgs/{orgId}/asset-categories/{id}/attributes', {
      params: { path: { orgId, id: start.id } }, body: { version: start.version, attributes: inputsOf(rows, start.attributes) },
    })),
    onSuccess: async () => {
      await refresh();
      onClose();
    },
    onError: (error) => error instanceof ApiError && refuse(refusedIn(rows, error)),
  });

  useEffect(() => {
    if (refusals > 0) {
      list.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [refusals]);

  // The menu that removed the field is gone, so the focus needs a new place.
  useEffect(() => {
    if (removals > 0) {
      add.current?.focus();
    }
  }, [removals]);

  const refuse = (found: Errors) => {
    setErrors(found);
    setRefusals((count) => count + 1);
  };
  const send = () => {
    const missing = missingIn(rows);
    if (Object.keys(missing).length > 0) {
      save.reset();
      refuse(missing);
    } else {
      setErrors({});
      save.mutate();
    }
  };
  const change = (id: string, part: Partial<FieldRow>) => {
    setRows((current) => current.map((row) => (row.id === id ? { ...row, ...part } : row)));
    setErrors(({ [id]: _solved, ...others }) => others);
  };
  const move = (index: number, by: -1 | 1) => setRows((current) => {
    const next = [...current];
    next.splice(index + by, 0, ...next.splice(index, 1));
    return next;
  });
  const remove = (id: string) => {
    setRows((current) => current.filter((row) => row.id !== id));
    setRemovals((count) => count + 1);
  };
  const inactive = start.attributes.filter(({ id, isActive }) => !isActive && !rows.some((row) => row.id === id));
  return (
    <EditDialog
      title={t('categories.fieldsOf', { name: start.name })}
      subtitle={t('categories.fieldsHelp')}
      error={save.error}
      isUnsaved={!save.isPending && !save.isSuccess && JSON.stringify(rows) !== JSON.stringify(first)}
      isSaving={save.isPending}
      onSave={send}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <VStack gap={4} ref={list}>
        {rows.length === 0 && <Text color="secondary">{t('categories.noFields')}</Text>}
        {rows.map((row, index) => (
          <Fragment key={row.id}>
            {index > 0 && <Divider />}
            <FieldEditor
              row={row}
              position={index}
              isLast={index === rows.length - 1}
              errors={errors[row.id] ?? {}}
              onChange={(part) => change(row.id, part)}
              onMove={(by) => move(index, by)}
              onRemove={() => remove(row.id)}
            />
          </Fragment>
        ))}
        <HStack>
          <Button ref={add} label={t('categories.addField')} onClick={() => setRows((current) => [...current, newRow()])} />
        </HStack>
        {inactive.length > 0 && (
          <VStack gap={2}>
            <Heading level={4} accessibilityLevel={3}>{t('categories.removed')}</Heading>
            <Text type="supporting" color="secondary">{t('categories.removedHelp')}</Text>
            {inactive.map((item) => (
              <HStack key={item.id} gap={2} hAlign="between" vAlign="center" wrap="wrap">
                <Text>{item.label}</Text>
                <Button
                  label={t('categories.restore', { name: item.label })}
                  variant="ghost"
                  onClick={() => setRows((current) => [...current, rowOf(item)])}
                />
              </HStack>
            ))}
          </VStack>
        )}
      </VStack>
    </EditDialog>
  );
}
