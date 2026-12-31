import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useOrgId } from '../assets/assets';
import { Sound } from '../messages/Sound';
import { useWorkTranscript } from './recording';

const AS_WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

/** The recording that the work was made from, the words of the machine and the words that a person has confirmed. */
export function WorkRecording({ workOrderId }: { workOrderId: string }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data, error } = useWorkTranscript(workOrderId);
  if (!data) {
    return <ProblemBanner error={error} />;
  }

  const { file, language, machineText, text } = data;
  return (
    <SettingsGroup title={t('recording.ofWork')} help={t('recording.ofWorkHelp')}>
      {file && (
        <Sound
          name={file.name}
          read={() => unwrap(api.GET('/api/v1/orgs/{orgId}/files/{id}/content', { params: { path: { orgId, id: file.id } }, parseAs: 'blob' }))}
        />
      )}
      <Text weight="semibold">{t('recording.confirmedWords')}</Text>
      <Text style={AS_WRITTEN}><span lang={language}>{text}</span></Text>
      {machineText && machineText !== text && (
        <>
          <Text weight="semibold">{t('recording.machineWords')}</Text>
          <Text color="secondary" style={AS_WRITTEN}><span lang={language}>{machineText}</span></Text>
        </>
      )}
    </SettingsGroup>
  );
}
