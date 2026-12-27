import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams, useSearchParams } from 'react-router';
import type { components } from '../../api/schema';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { InstructionNotices } from '../translations/InstructionNotices';
import { useInstruction } from '../translations/useInstruction';
import { PhoneForm } from './PhoneForm';
import { useProcedureFiles } from './procedureFiles';
import { canWriteProcedures, editProcedureAddress, procedureAddress, useDraft, useProcedure, useVersion } from './procedures';
import { readOriginal } from './readPart';

/** Without a number in the address the draft is meant. */
const numberOf = (text: string | null) => (text !== null && /^[1-9]\d{0,8}$/.test(text) ? Number(text) : null);

interface VersionProps {
  id: string;
  version: components['schemas']['PublishedProcedureDetail'];
  /** Counts the new starts of the form. The translation stays through them. */
  round: number;
  onRestart: () => void;
}

/** A published version as the person on site reads it, so also in translation. */
function VersionForm({ id, version, round, onRestart }: VersionProps) {
  const { versionId, number, title, definition, files } = version;
  const instruction = useInstruction(version);
  const { read } = instruction;
  return (
    <>
      <InstructionNotices instruction={instruction} />
      <PhoneForm
        key={round}
        tried={{ id, number }}
        title={read(versionId, 'title', title)}
        definition={definition}
        files={files}
        read={read}
        onRestart={onRestart}
      />
    </>
  );
}

/** The phone preview of a draft or of a published version. It creates no work and stores no answer. */
export default function PreviewPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [search] = useSearchParams();
  const canWrite = canWriteProcedures(useSignedIn());
  const [round, setRound] = useState(0);
  const asked = numberOf(search.get('version'));
  const procedure = useProcedure(id);
  // Who may not see drafts gets the newest version.
  const number = asked ?? (canWrite ? null : procedure.data?.publishedNumber ?? null);
  const isDraft = number === null;
  const draft = useDraft(id, isDraft && canWrite);
  const version = useVersion(id, number);
  const draftFiles = useProcedureFiles(id, isDraft && canWrite);
  const error = procedure.error ?? (isDraft ? draft.error ?? draftFiles.error : version.error);
  const faults = isDraft ? draft.data?.faults.length ?? 0 : 0;
  const title = isDraft ? procedure.data?.title : version.data?.title;
  const isLoaded = isDraft ? draft.data && draftFiles.data : version.data;
  const restart = () => setRound((last) => last + 1);
  return (
    <Page
      title={title ? t('procedures.previewTitle', { name: title }) : t('procedures.preview')}
      actions={<Link href={procedureAddress(id)}>{t('procedures.toProcedure')}</Link>}
    >
      <ProblemBanner error={error} />
      <Text type="supporting" color="secondary">
        {isDraft ? t('procedures.previewDraftHelp') : t('procedures.previewVersionHelp', { number })}
      </Text>
      {faults > 0 && (
        <Banner
          status="warning"
          container="card"
          title={t('procedures.previewFaults', { count: faults })}
          endContent={<Link href={editProcedureAddress(id)}>{t('procedures.toFaults')}</Link>}
        />
      )}
      {!error && !isLoaded && <Spinner label={t('common.loading')} />}
      {!isDraft && version.data && (
        <VersionForm key={version.data.number} id={id} version={version.data} round={round} onRestart={restart} />
      )}
      {isDraft && draft.data && draftFiles.data && title !== undefined && faults === 0 && (
        // Whoever tries out a draft reads what stands in it. Only a published version has a translation.
        <PhoneForm
          key={round}
          tried={{ id, number }}
          title={{ text: title, lang: undefined }}
          definition={draft.data.definition}
          files={draftFiles.data}
          read={readOriginal}
          onRestart={restart}
        />
      )}
    </Page>
  );
}
