import { Badge } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';

/** Says in words that a record came with the sample data and is not a real one. */
export function SampleMark() {
  return <Badge variant="info" label={useTranslation().t('samples.mark')} />;
}
