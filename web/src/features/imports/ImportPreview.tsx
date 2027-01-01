import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { saveFile } from '../../shell/saveFile';
import { useOrgId } from '../locations/locations';
import { ImportIssues } from './ImportIssues';
import { StepHeading } from './StepHeading';
import { isOutdated, isUncertain, readErrors, type ImportDetails } from './imports';

interface Props {
  details: ImportDetails;
  /** Why the import did not work, and whether it is running now. */
  error: Error | null;
  isApplying: boolean;
  onApply: () => void;
  onCheckAgain: () => void;
}

/** What an import would do. Nothing of the file is a record yet. */
export function ImportPreview({ details, error, isApplying, onApply, onCheckAgain }: Props) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const { rowCount, validCount, skippedCount, invalidCount } = details;
  const report = useMutation({
    mutationFn: () => readErrors(orgId, details.id, i18n.language),
    onSuccess: (file) => saveFile(file, 'errors.csv'),
  });
  const summary = () => {
    if (invalidCount > 0) {
      return <Banner status="error" container="card" title={t('imports.blocked')} />;
    }

    return <Banner status="info" container="card" title={t(validCount > 0 ? 'imports.ready' : 'imports.nothingNew')} />;
  };
  return (
    <VStack gap={4}>
      <StepHeading title={t('imports.preview')} />
      {summary()}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('imports.rows')}>{rowCount}</MetadataListItem>
        <MetadataListItem label={t('imports.new')}>{validCount}</MetadataListItem>
        <MetadataListItem label={t('imports.skipped')}>{skippedCount}</MetadataListItem>
        <MetadataListItem label={t('imports.faulty')}>{invalidCount}</MetadataListItem>
      </MetadataList>
      <ImportIssues details={details} />
      <ProblemBanner error={report.error} />
      {isUncertain(error) && <Banner role="alert" status="warning" container="card" title={t('imports.uncertain')} />}
      <ProblemBanner
        error={error}
        endContent={isOutdated(error) && <Button label={t('imports.checkAgain')} onClick={onCheckAgain} />}
      />
      {details.kind === 'People' && invalidCount === 0 && validCount > 0 && <Text type="supporting">{t('imports.peopleHelp')}</Text>}
      <HStack gap={2} wrap="wrap">
        {invalidCount > 0 && (
          <Button label={t('imports.downloadErrors')} isLoading={report.isPending} onClick={() => report.mutate()} />
        )}
        <Button
          label={t('imports.apply', { count: validCount })}
          variant="primary"
          isDisabled={invalidCount > 0 || validCount === 0 || isOutdated(error)}
          isLoading={isApplying}
          onClick={onApply}
        />
      </HStack>
    </VStack>
  );
}
