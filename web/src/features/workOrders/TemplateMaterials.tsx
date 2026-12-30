import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import type { Entry } from '../assets/assets';
import { NumberField } from '../parts/StockFields';
import type { Numbers } from '../parts/useNumbers';
import { TYPES_OF } from '../procedures/procedureFiles';
import { useVersion, type ProcedureEntry } from '../procedures/procedures';
import { VendorPicker } from '../purchasing/VendorPicker';
import { TemplatePartFields, type TemplatePartRefusals } from './TemplatePartFields';
import { seenMaterials, type TemplatePart } from './templateParts';
import type { WorkOrderTemplateItem } from './templates';

type MaterialName = keyof TemplatePartRefusals | 'parts' | 'requiresParts' | 'expectedCost' | 'currency' | 'documentId' | 'vendorId';
type NamedReference = NonNullable<WorkOrderTemplateItem['materials']['document']>;

function DocumentField({ procedure, stored, field }: {
  procedure: ProcedureEntry; stored: NamedReference | null; field: ReturnType<Form<string>['field']>;
}) {
  const { t } = useTranslation();
  const { data, error } = useVersion(procedure.id, procedure.number);
  const documents = (data?.files ?? []).filter(({ contentType }) => (TYPES_OF.document as readonly string[]).includes(contentType));
  const options = documents.map(({ id, name }) => ({ value: id, label: name }));
  const isElsewhere = stored !== null && stored.id === field.value && !documents.some(({ id }) => id === stored.id);
  const { onChange, value, ...rest } = field;
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...rest}
        label={t('templateMaterials.document')}
        description={t('templateMaterials.documentHelp')}
        placeholder={t('common.choose')}
        options={isElsewhere ? [{ value: stored.id, label: stored.name }, ...options] : options}
        value={value === '' ? null : value}
        onChange={(next) => onChange(next ?? '')}
        hasClear
      />
    </>
  );
}

/** The parts, the expected cost, the document and the vendor that new work gets. What the person may not see is named as hidden. */
export function TemplateMaterials({ form, numbers, parts, onParts, vendor, onVendor, procedure, document }: {
  form: Pick<Form<MaterialName>, 'field'>; numbers: Numbers;
  parts: readonly TemplatePart[]; onParts: (next: TemplatePart[]) => void;
  vendor: Entry | null; onVendor: (next: Entry | null) => void;
  procedure: ProcedureEntry | null; document: NamedReference | null;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const sees = seenMaterials(account);
  const requiresParts = form.field('requiresParts');
  const hidden = (text: string) => <Text color="secondary">{text}</Text>;
  return (
    <VStack gap={4} role="group" aria-label={t('templateMaterials.title')}>
      <VStack gap={1}>
        <Text type="label">{t('templateMaterials.title')}</Text>
        <Text type="supporting" color="secondary">{t('templateMaterials.help')}</Text>
      </VStack>
      {sees.parts
        ? (
          <TemplatePartFields
            parts={parts}
            onChange={onParts}
            numbers={numbers}
            status={form.field('parts').status}
            refusals={{
              quantity: form.field('quantity').status,
              spareQuantity: form.field('spareQuantity').status,
              needsSerial: form.field('needsSerial').status,
            }}
          />
        )
        : hidden(t('templateMaterials.hiddenParts'))}
      <CheckboxInput
        label={t('templateMaterials.requiresParts')}
        value={requiresParts.value !== ''}
        onChange={(isOn) => requiresParts.onChange(isOn ? 'yes' : '')}
      />
      {sees.cost
        ? (
          <>
            <NumberField
              label={t('templateMaterials.expectedCost')}
              description={t('templateMaterials.expectedCostHelp')}
              field={form.field('expectedCost')}
              numbers={numbers}
            />
            <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
          </>
        )
        : hidden(t('templateMaterials.hiddenCost'))}
      {procedure
        ? <DocumentField key={procedure.id} procedure={procedure} stored={document} field={form.field('documentId')} />
        : <Text type="supporting" color="secondary">{t('templateMaterials.noDocument')}</Text>}
      {sees.vendor
        ? (
          <VStack gap={1}>
            <VendorPicker value={vendor} onChange={onVendor} status={form.field('vendorId').status} />
            <Text type="supporting" color="secondary">{t('templateMaterials.vendorHelp')}</Text>
            {vendor === null && !isAllowed(account, 'ViewVendors') && hidden(t('templateMaterials.otherVendor'))}
          </VStack>
        )
        : hidden(t('templateMaterials.hiddenVendor'))}
    </VStack>
  );
}
