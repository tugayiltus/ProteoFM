import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { FindingTable } from '../findings/FindingTable';
import { RelatedWork } from '../findings/RelatedWork';
import type { InspectionResultPage } from './results';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

type Finding = InspectionResultPage['findings'][number];

/** What was done about one finding. A correction that did not hold stays readable. */
function Measures({ finding: { item, corrections } }: { finding: Finding }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <VStack gap={2}>
      {item.correctiveWork && (
        <VStack gap={1}>
          <Text type="label">{t('findings.correctiveWork')}</Text>
          <RelatedWork work={item.correctiveWork} />
        </VStack>
      )}
      {corrections.length === 0 && <Text color="secondary">{t('findings.noCorrections')}</Text>}
      {corrections.map(({ rootCause, correction, prevention, correctedAt }) => (
        <VStack key={correctedAt} gap={1}>
          <Text style={WRITTEN}>{`${t('findings.rootCause')}: ${rootCause}`}</Text>
          <Text style={WRITTEN}>{`${t('findings.correction')}: ${correction}`}</Text>
          {prevention && <Text style={WRITTEN}>{`${t('findings.prevention')}: ${prevention}`}</Text>}
          <Text type="supporting" color="secondary">{dateTimeIn(item.timeZone, correctedAt)}</Text>
        </VStack>
      ))}
    </VStack>
  );
}

/** What the inspection found, who takes care of it, and what was done. */
export function ResultFindings({ findings }: { findings: Finding[] }) {
  const { t } = useTranslation();
  if (findings.length === 0) {
    return (
      <SettingsGroup title={t('findings.title')}>
        <Text color="secondary">{t('inspectionResult.noFindings')}</Text>
      </SettingsGroup>
    );
  }

  return (
    <>
      <SettingsGroup title={t('findings.title')}>
        <FindingTable isFolded label={t('findings.title')} items={findings.map(({ item }) => item)} />
      </SettingsGroup>
      <SettingsGroup title={t('inspectionResult.measures')}>
        <List hasDividers aria-label={t('inspectionResult.measures')}>
          {findings.map((finding) => (
            <ListItem key={finding.item.id} label={finding.item.title} description={<Measures finding={finding} />} />
          ))}
        </List>
      </SettingsGroup>
    </>
  );
}
