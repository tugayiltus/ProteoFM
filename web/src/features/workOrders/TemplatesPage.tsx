import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowed } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { Turned } from '../../shell/Turned';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { TranslatedText } from '../translations/TranslatedText';
import { typeName } from '../workCatalog/workCatalog';
import { TemplateDialog } from './TemplateDialog';
import { useRefreshTemplates, useTemplates, type WorkOrderTemplateItem } from './templates';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TYPE_WIDTH = 140;
const PRIORITY_WIDTH = 120;
const ACTIONS_WIDTH = 90;

type Row = WorkOrderTemplateItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'deactivate'; item: WorkOrderTemplateItem } | null;

const textsOf = ({ id, name, title, description }: WorkOrderTemplateItem) => ({ id, texts: { name, title, description } });

/** What the form of new work can start with. */
export default function TemplatesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const address = useAddressFilter();
  const { data, error } = useTemplates({ ...address, search: useDebounced(address.search) });
  const refresh = useRefreshTemplates();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const state = useMutation({
    mutationFn: ({ id, version, isActive }: WorkOrderTemplateItem) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/work-order-templates/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/work-order-templates/{id}/activate', request));
    },
    onSettled: () => {
      close();
      return refresh();
    },
  });
  /** A new action takes the message of the last one away. */
  const show = (next: Open) => {
    state.reset();
    setOpen(next);
  };
  const canManage = isAllowed(account, 'ManageCategories');
  const closing = open?.what === 'deactivate' ? open.item : null;
  return (
    <Page
      title={t('templates.title')}
      actions={canManage && <Button label={t('templates.add')} variant="primary" onClick={() => show({ what: 'add' })} />}
    >
      <ProblemBanner error={state.error} />
      <Turned by={state} />
      {state.isSuccess && <Done text={t('common.saved')} />}
      <ListFrame
        address={address}
        searchLabel={t('templates.search')}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('departments.active'), inactive: t('departments.inactive') } }}
        none={t('templates.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('templates.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('templates.template'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <TranslatedText kind="Template" shown="name" isName source={textsOf(item)} all={data?.items.map(textsOf) ?? []} />
                  {!item.isActive && <HStack><Badge label={t('departments.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'workType',
              header: t('approvals.workType'),
              width: proportional(1, { minWidth: TYPE_WIDTH }),
              renderCell: ({ workType }) => <Text>{typeName(t, workType)}</Text>,
            },
            {
              key: 'priority',
              header: t('requestCategories.priority'),
              width: proportional(1, { minWidth: PRIORITY_WIDTH }),
              renderCell: ({ priority }) => <Text>{t(`priority.${priority}`)}</Text>,
            },
            ...(canManage ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item: Row) => (
                <RowMenu
                  name={item.name}
                  isActive={item.isActive}
                  items={[{ label: t('departments.edit'), onClick: () => show({ what: 'edit', item }) }]}
                  onActivate={() => state.mutate(item)}
                  onDeactivate={() => show({ what: 'deactivate', item })}
                />
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && (
        <TemplateDialog template={open.what === 'edit' ? open.item : null} onClose={close} />
      )}
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={close}
        title={t('departments.deactivateTitle', { name: closing?.name ?? '' })}
        description={t('templates.question')}
        actionLabel={t('locations.deactivate')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={state.isPending}
        onAction={() => closing && state.mutate(closing)}
      />
    </Page>
  );
}
