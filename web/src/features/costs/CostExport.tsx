import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { EXPORT_FORMATS } from '../parts/parts';
import { useCostExport, type CostFilter } from './costs';

/** Every line of the filter as a file, not only the page on the screen. */
export function CostExport({ filter }: { filter: CostFilter }) {
  const { t } = useTranslation();
  const file = useCostExport(filter);
  return (
    <VStack gap={2}>
      <ProblemBanner error={file.error} />
      {filter.currency && <Text>{t('costs.exportCurrencies')}</Text>}
      <HStack gap={2} wrap="wrap">
        {EXPORT_FORMATS.map((format) => (
          <Button
            key={format}
            label={t('stock.export', { format: format === 'Csv' ? 'CSV' : 'Excel' })}
            isLoading={file.isPending && file.variables === format}
            isDisabled={file.isPending}
            onClick={() => file.mutate(format)}
          />
        ))}
      </HStack>
    </VStack>
  );
}
