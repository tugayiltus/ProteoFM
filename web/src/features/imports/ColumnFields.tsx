import { Grid } from '@astryxdesign/core/Grid';
import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import type { Column } from './columns';
import { fieldLabel, reasonText } from './imports';

/** No field has this name, and a list cannot hold an entry without a value. */
const LEFT_OUT = '-';
const LONGEST_LABEL = 60;
const COLUMN_WIDTH = 240;

const shorten = (text: string) => (text.length > LONGEST_LABEL ? `${text.slice(0, LONGEST_LABEL)}…` : text);

interface Props {
  columns: readonly Column[];
  fields: readonly string[];
  isDisabled: boolean;
  onChoose: (column: Column, field: string | null) => void;
}

/** Each column of the file with the field that it stands for. */
export function ColumnFields({ columns, fields, isDisabled, onChoose }: Props) {
  const { t } = useTranslation();
  const leaveOut = { value: LEFT_OUT, label: t('imports.leaveOut') };
  const known = fields.map((field) => ({ value: field, label: fieldLabel(t, field) }));
  return (
    <Grid columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={4}>
      {columns.map((column) => {
        const { header, numbers, field, error } = column;
        return (
          <Selector
            key={header}
            label={header === '' ? t('imports.noHeader', { number: numbers[0] }) : shorten(header)}
            value={field === null ? LEFT_OUT : field ?? ''}
            placeholder={t('common.choose')}
            // A column without a header can only be left out.
            options={header === '' ? [leaveOut] : [leaveOut, ...known]}
            onChange={(value) => onChoose(column, value === LEFT_OUT ? null : value)}
            isDisabled={isDisabled}
            {...(error !== undefined && { status: { type: 'error', message: reasonText(t, error) } })}
          />
        );
      })}
    </Grid>
  );
}
