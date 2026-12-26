import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedSomewhere } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { sampleName } from '../../shell/samples';
import { useForm, type Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { typeName } from '../workCatalog/workCatalog';
import { Suggestions } from './Suggestions';
import { editProcedureAddress, PROCEDURES_ADDRESS, SECTORS, type ProcedureItem } from './procedures';
import { limited, LONGEST } from './textLimits';
import { useNewProcedure, useProcedureChanges } from './useProcedureChanges';

interface PickerProps { value: Entry | null; onChange: (entry: Entry | null) => void; status: ReturnType<Form<string>['field']>['status'] }

/** The kind of equipment that the procedure is written for. It may stay open. */
function EquipmentPicker(props: PickerProps) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/asset-categories', { params: { path: { orgId }, query } }));
    return items.map((item) => ({ id: item.id, label: sampleName(t, item) }));
  }, [orgId, t]);
  return <RecordPicker {...props} label={t('categories.category')} placeholder={t('procedures.noCategory')} none={t('categories.none')} find={find} />;
}

/** The details of a new or an existing procedure. The form itself is written in the editor. */
export function ProcedureDialog({ procedure, onClose }: { procedure: ProcedureItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const account = useSignedIn();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(procedure);
  const create = useNewProcedure();
  const { change, refresh } = useProcedureChanges(start?.id ?? '');
  const [category, setCategory] = useState<Entry | null>(start?.assetCategory ? { id: start.assetCategory.id, label: start.assetCategory.name } : null);
  const [workType, setWorkType] = useState<Entry | null>(start?.workType ? { id: start.workType.id, label: typeName(t, start.workType) } : null);
  const form = useForm({
    initial: {
      code: start?.code ?? '', title: start?.title ?? '', description: start?.description ?? '',
      sector: start?.sector ?? '', subSector: start?.subSector ?? '',
      assetCategoryId: start?.assetCategory?.id ?? '', workTypeId: start?.workType?.id ?? '',
    },
    required: ['code', 'title'],
    submit: async (values) => {
      const body = {
        code: values.code.trim(),
        title: values.title.trim(),
        description: values.description.trim() || null,
        sector: oneOf(SECTORS, values.sector),
        subSector: values.subSector.trim() || null,
        assetCategoryId: values.assetCategoryId || null,
        workTypeId: values.workTypeId || null,
      };
      if (start) {
        await change({ version: start.version, ...body });
        onClose();
        return;
      }

      const id = await create(body);
      onClose();
      await navigate(id ? editProcedureAddress(id) : PROCEDURES_ADDRESS);
    },
  });
  const { value: sector, status: sectorStatus } = form.field('sector');
  return (
    <EditDialog
      title={start ? t('procedures.detailsTitle', { name: start.title }) : t('procedures.new')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...limited(form.field('title'), LONGEST.title)} label={t('procedures.name')} />
          {!start && <Suggestions title={form.values.title} />}
          <TextInput {...limited(form.field('code'), LONGEST.code)} label={t('locations.code')} description={t('procedures.codeHelp')} hasAutoCorrect={false} />
          <TextArea {...limited(form.field('description'), LONGEST.description)} label={t('requests.description')} maxLength={LONGEST.description} />
          <Selector
            label={t('procedures.sector')}
            value={sector || null}
            placeholder={t('procedures.noSector')}
            options={SECTORS.map((value) => ({ value, label: t(`procedures.sectors.${value}`) }))}
            onChange={(value) => form.set('sector', value ?? '')}
            hasClear
            {...(sectorStatus && { status: sectorStatus })}
          />
          <TextInput {...limited(form.field('subSector'), LONGEST.subSector)} label={t('procedures.subSector')} />
          {isAllowedSomewhere(account, 'ViewAssets') && (
            <EquipmentPicker
              value={category}
              onChange={(entry) => {
                setCategory(entry);
                form.set('assetCategoryId', entry?.id ?? '');
              }}
              status={form.field('assetCategoryId').status}
            />
          )}
          {isAllowedSomewhere(account, 'ViewWorkOrders') && (
            <WorkTypePicker
              value={workType}
              onChange={(entry) => {
                setWorkType(entry);
                form.set('workTypeId', entry?.id ?? '');
              }}
              status={form.field('workTypeId').status}
              isRequired={false}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
