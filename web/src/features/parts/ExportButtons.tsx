import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { EXPORT_FORMATS, useStockExport, type StockPlace } from './parts';

/** The whole list as a file, not only the page on the screen. */
export function ExportButtons({ what, place }: { what: 'stock' | 'movements'; place: StockPlace }) {
  const { t } = useTranslation();
  const file = useStockExport(what, place);
  return (
    <VStack gap={2}>
      <ProblemBanner error={file.error} />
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
