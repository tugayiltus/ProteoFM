import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import type { Numbers } from '../parts/useNumbers';

/** What a vendor asks for one pack of a part. */
export function PriceFields({ form, line, numbers, units }: {
  form: Pick<Form<string>, 'field'>; line: string; numbers: Numbers; units?: string | undefined;
}) {
  const { t } = useTranslation();
  const field = (name: string) => form.field(`${line}.${name}`);
  return (
    <>
      <NumberField label={t('purchases.packSize')} description={t('purchases.packSizeHelp')} field={field('packSize')} numbers={numbers} units={units} />
      <NumberField label={t('purchases.packPrice')} description={t('purchases.packPriceHelp')} field={field('packPrice')} numbers={numbers} />
      <NumberField label={t('purchases.discount')} field={field('discountPercent')} numbers={numbers} units="%" />
      <NumberField label={t('purchases.taxRate')} field={field('taxPercent')} numbers={numbers} units="%" />
      <NumberField label={t('purchases.carriage')} description={t('purchases.carriageHelp')} field={field('carriage')} numbers={numbers} />
      <NumberField label={t('purchases.deliveryDays')} field={field('deliveryDays')} numbers={numbers} units={t('purchases.days')} isInteger />
      <TextInput {...field('vendorCode')} label={t('purchases.vendorCode')} description={t('purchases.vendorCodeHelp')} />
    </>
  );
}
