import { Button } from '@astryxdesign/core/Button';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useOrgId } from '../assets/assets';
import { ASSIGNMENT_MODES, useAssignmentPolicy, useSendWorkforce, type AssignmentPolicyItem } from './workforce';

/** Another site is another rule. */
const SUBJECTS = ['site'];

function PolicyForm({ policy }: { policy: AssignmentPolicyItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const [mode, setMode] = useState(policy.mode);
  const save = useMutation({
    mutationFn: () => {
      const { facilityId, version } = policy;
      const body = { version, mode };
      return send(['assignment-policy', orgId, facilityId, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/assignment-policies/{facilityId}', { params: { path: { orgId, facilityId } }, headers, body }))
      ));
    },
  });
  return (
    <VStack gap={4}>
      <UnsavedChanges isUnsaved={mode !== policy.mode && !save.isPending} subjects={SUBJECTS} />
      <ProblemBanner error={save.error} />
      <Unconfirmed error={save.error} />
      {save.isSuccess && mode === policy.mode && <Done text={t('common.saved')} />}
      <RadioList
        label={t('workforce.mode')}
        value={mode}
        onChange={(next) => {
          save.reset();
          setMode(next as typeof mode);
        }}
      >
        {ASSIGNMENT_MODES.map((one) => (
          <RadioListItem key={one} value={one} label={t(`workforce.modes.${one}`)} description={t(`workforce.modeHelp.${one}`)} />
        ))}
      </RadioList>
      <HStack>
        <Button label={t('common.save')} variant="primary" isDisabled={mode === policy.mode} isLoading={save.isPending} onClick={() => save.mutate()} />
      </HStack>
    </VStack>
  );
}

/** How far the site lets the assistant assign new work. A person can always assign by hand, and that choice stays. */
export function AssignmentTab({ site }: { site: string }) {
  const { t } = useTranslation();
  const { data, error } = useAssignmentPolicy(site);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <PolicyForm policy={data} />}
    </>
  );
}
