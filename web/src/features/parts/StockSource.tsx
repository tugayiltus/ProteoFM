import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm, type Form } from '../../shell/useForm';
import { useLines } from '../purchasing/useLines';
import { BinFields, NumberField, PartPicker, StockDialog } from './StockFields';
import { useBins, useStockChanges, type PartEntry } from './parts';
import { useStockSource, type SourcePlace, type StockSourceItem } from './supply';
import { useNumbers, type Numbers } from './useNumbers';

function NewSourceDialog({ place, onClose }: { place: SourcePlace; onClose: () => void }) {
  const { t } = useTranslation();
  const { addSource } = useStockChanges();
  const form = useForm({
    initial: { name: '' },
    required: ['name'],
    submit: async ({ name }) => {
      await addSource({ partId: place.partId ?? null, warehouseId: place.warehouseId ?? null, name: name.trim() });
      onClose();
    },
  });
  return (
    <StockDialog title={t('stockSources.add')} saveLabel={t('stockSources.add')} form={form} onClose={onClose}>
      <Text>{t('stockSources.addHelp')}</Text>
      <TextInput {...form.field('name')} label={t('stockSources.name')} description={t('stockSources.nameHelp')} />
    </StockDialog>
  );
}

/** One bin of the list. The source of a store asks for the part, the source of a part for the store. */
function ListLine({ line, place, form, numbers }: { line: string; place: SourcePlace; form: Form<string>; numbers: Numbers }) {
  const { t } = useTranslation();
  const [part, setPart] = useState<PartEntry | null>(null);
  const bins = useBins(place.warehouseId ?? '');
  return (
    <>
      {place.warehouseId ? (
        <>
          <ProblemBanner error={bins.error} />
          <PartPicker
            value={part}
            onChange={(next) => {
              setPart(next);
              form.set(`${line}.partId`, next?.id ?? '');
            }}
            status={form.field(`${line}.partId`).status}
          />
          <Selector
            {...form.field(`${line}.binId`)}
            label={t('warehouses.bin')}
            placeholder={t('common.choose')}
            options={(bins.data ?? []).filter(({ isActive }) => isActive).map(({ id, code }) => ({ value: id, label: code }))}
            hasSearch
          />
        </>
      ) : <BinFields permission="CountStock" warehouse={form.field(`${line}.warehouseId`)} bin={form.field(`${line}.binId`)} />}
      <NumberField
        label={t('stock.quantity')}
        field={form.field(`${line}.quantity`)}
        numbers={numbers}
        units={part ? t(`parts.unitShort.${part.unit}`) : undefined}
      />
    </>
  );
}

/** Books the quantities that the other system has sent. After a conflict the next try uses the newer version and keeps the entries. */
function ListDialog({ source, place, onClose }: { source: StockSourceItem; place: SourcePlace; onClose: () => void }) {
  const { t } = useTranslation();
  const { reconcile } = useStockChanges();
  const numbers = useNumbers();
  const { lines, add, remove, send } = useLines(1);
  const addButton = useRef<HTMLButtonElement>(null);
  const form = useForm<string>({
    initial: { source: '' },
    required: ['source', ...lines.flatMap((line) => [`${line}.${place.warehouseId ? 'partId' : 'warehouseId'}`, `${line}.binId`, `${line}.quantity`])],
    submit: async (values) => {
      numbers.check(lines.map((line) => `${line}.quantity`));
      await send(() => reconcile(source.id, {
        source: values.source?.trim() ?? '',
        version: source.version,
        bins: lines.map((line) => ({
          partId: place.partId ?? values[`${line}.partId`] ?? '',
          binId: values[`${line}.binId`] ?? '',
          quantity: Number(values[`${line}.quantity`]),
        })),
      }));
      onClose();
    },
  });
  return (
    <StockDialog
      title={t('stockSources.book')}
      saveLabel={t('stockSources.book')}
      form={form}
      isChanged={lines.length > 1}
      onClose={onClose}
    >
      <Text>{t('stockSources.bookHelp')}</Text>
      <TextInput {...form.field('source')} label={t('stockSources.from')} description={t('stockSources.fromHelp', { name: source.name })} />
      {lines.map((line, index) => (
        <VStack key={line} gap={3} role="group" aria-label={t('stockSources.line', { number: index + 1 })}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text weight="semibold">{t('stockSources.line', { number: index + 1 })}</Text>
            {lines.length > 1 && (
              <Button
                label={t('purchases.removeLine', { number: index + 1 })}
                variant="ghost"
                onClick={() => {
                  remove(line);
                  addButton.current?.focus();
                }}
              />
            )}
          </HStack>
          <ListLine line={line} place={place} form={form} numbers={numbers} />
        </VStack>
      ))}
      <HStack><Button ref={addButton} label={t('purchases.addLine')} onClick={add} /></HStack>
    </StockDialog>
  );
}

/** Which other system keeps the quantities of a part or a store, and when its last list came. */
export function StockSource({ place, mayManage, mayCount }: { place: SourcePlace; mayManage: boolean; mayCount: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { removeSource } = useStockChanges();
  const { data, error } = useStockSource(place);
  const [open, setOpen] = useState<'add' | 'book' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const source = data?.items[0];
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('stockSources.title')}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !source && <Text>{t(place.partId ? 'stockSources.noneOfPart' : 'stockSources.noneOfStore')}</Text>}
      {source && (
        <>
          <Text>{t('stockSources.keptBy', { name: source.name })}</Text>
          <Text>
            {source.lastReconciledAt === null ? t('stockSources.noList') : t('stockSources.lastList', { time: dateTime(source.lastReconciledAt) })}
          </Text>
        </>
      )}
      <HStack gap={2} wrap="wrap">
        {data && !source && mayManage && <Button label={t('stockSources.add')} onClick={() => setOpen('add')} />}
        {source && mayCount && <Button label={t('stockSources.book')} onClick={() => setOpen('book')} />}
        {source && mayManage && (
          <ConfirmButton
            label={t('stockSources.remove')}
            question={t('stockSources.removeQuestion', { name: source.name })}
            subject={source.id}
            onConfirm={() => removeSource(source.id)}
          />
        )}
      </HStack>
      {open === 'add' && <NewSourceDialog place={place} onClose={close} />}
      {open === 'book' && source && <ListDialog source={source} place={place} onClose={close} />}
    </VStack>
  );
}
