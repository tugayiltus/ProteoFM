import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import type { ProcedureFault } from './faults';

/** What the check has found at one field or one section. */
export function FaultNote({ faults }: { faults: ProcedureFault[] }) {
  const { t } = useTranslation();
  const texts = [...new Set(faults.map(({ kind }) => t(`procedures.faults.${kind}`)))];
  return texts.length > 0 ? <Banner status="warning" container="card" title={texts.join(' ')} /> : null;
}
