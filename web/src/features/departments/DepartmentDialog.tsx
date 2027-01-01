import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Typeahead, type SearchSource } from '@astryxdesign/core/Typeahead';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { fullName, useAllDepartments, useRefreshDepartments, type DepartmentItem } from './departments';

const LARGEST_ANSWER = 20;

interface Parent { id: string; label: string }

/** The department and everything below it. */
function withAllBelow(ownId: string, departments: readonly DepartmentItem[]): ReadonlySet<string> {
  const found = new Set([ownId]);
  // The set grows while it is read, so the departments further down follow.
  for (const id of found) {
    departments.filter(({ parentId }) => parentId === id).forEach((below) => found.add(below.id));
  }

  return found;
}

/** Finds active departments by name or code, without the one that is being edited and those below it. */
function useParentSource(ownId: string | undefined): SearchSource<Parent> {
  const orgId = useSignedIn().organization.id;
  const { data: all } = useAllDepartments(ownId !== undefined);
  return useMemo(() => {
    const refused = ownId === undefined ? new Set<string>() : withAllBelow(ownId, all ?? []);
    const find = async (search: string) => {
      const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
      const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query } }));
      return items.filter(({ id }) => !refused.has(id)).map(({ id, path, name }) => ({ id, label: fullName(path, name) }));
    };
    return { search: (text) => find(text), bootstrap: () => find('') };
  }, [orgId, ownId, all]);
}

/** The name, the place and the manager of a new or an existing department. */
export function DepartmentDialog({ department, onClose }: { department: DepartmentItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshDepartments();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(department);
  const [parent, setParent] = useState<Parent | null>(
    start?.parentId ? { id: start.parentId, label: start.path.join(' › ') } : null,
  );
  const [manager, setManager] = useState<PersonItem | null>(start?.manager ?? null);
  const source = useParentSource(start?.id);
  const form = useForm({
    initial: { name: start?.name ?? '', code: start?.code ?? '', parentId: start?.parentId ?? '', managerId: start?.manager?.id ?? '' },
    required: ['name', 'code'],
    submit: async (values) => {
      const body = {
        name: values.name.trim(), code: values.code.trim(), parentId: values.parentId || null, managerId: values.managerId || null,
      };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/departments/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  const { status: parentStatus } = form.field('parentId');
  const { status: managerStatus } = form.field('managerId');
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('departments.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <TextInput {...form.field('code')} label={t('locations.code')} hasAutoCorrect={false} />
          <Typeahead
            label={t('departments.parent')}
            placeholder={t('departments.noParent')}
            searchSource={source}
            value={parent}
            onChange={(item) => {
              setParent(item);
              form.set('parentId', item?.id ?? '');
            }}
            maxMenuItems={LARGEST_ANSWER}
            emptySearchText={t('departments.none')}
            hasEntriesOnFocus
            {...(parentStatus && { status: parentStatus })}
          />
        </VStack>
      </form>
      <PeoplePicker
        label={t('departments.manager')}
        help={t('departments.managerHelp')}
        chosen={manager ? [manager] : []}
        onChange={([person]) => {
          setManager(person ?? null);
          form.set('managerId', person?.id ?? '');
        }}
        isSingle
        {...(managerStatus && { status: managerStatus })}
      />
    </EditDialog>
  );
}
