import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { Camera } from '../labels/Camera';
import { isCounted, type PartUnit } from './parts';

const NONE: readonly string[] = [];

/** The code of the part and the numbers of its pieces. The scan only fills in the code: nothing is moved by it. */
export function SerialFields({ form, unit, isNeeded, out = NONE }: {
  form: Pick<Form<'code' | 'serials'>, 'field' | 'set'>; unit: PartUnit;
  /** Whether each piece needs its number. */
  isNeeded: boolean;
  /** The numbers that can come back. */
  out?: readonly string[];
}) {
  const { t } = useTranslation();
  const [scans, setScans] = useState(0);
  return (
    <>
      <Camera
        // A read code turns the camera off.
        key={scans}
        onText={(text) => {
          form.set('code', text.trim());
          setScans(scans + 1);
          return true;
        }}
      />
      <TextInput
        {...form.field('code')}
        label={t('stock.partCode')}
        description={t('stock.partCodeHelp')}
        onKeyDown={(event) => {
          // A hand scanner ends with this key. The form still needs the person.
          if (event.key === 'Enter') {
            event.preventDefault();
          }
        }}
      />
      {isCounted(unit) && (
        <>
          {out.length > 0 && <Text>{t('stock.serialsOut', { serials: out.join(', ') })}</Text>}
          <TextArea {...form.field('serials')} label={t('stock.serials')} description={t('stock.serialsHelp')} isRequired={isNeeded} />
        </>
      )}
    </>
  );
}
