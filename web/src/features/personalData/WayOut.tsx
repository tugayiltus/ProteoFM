import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useSession } from '../../api/session';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { ConfirmIdentity } from './ConfirmIdentity';

type Proof = components['schemas']['IdentityConfirmationRequest'];

const SEND = {
  leave: (body: Proof) => unwrap(api.POST('/api/v1/profile/leave', { body })),
  close: (body: Proof) => unwrap(api.POST('/api/v1/profile/close', { body })),
};

/** The warning is read before the password is asked for. */
const takeFocus = (warning: HTMLElement | null) => warning?.focus();

interface Props { way: keyof typeof SEND; title: string; help: string; warning: string; action: string }

/** One of the two ways out: leaving the current organization, or closing the account. Both end the session. */
export function WayOut({ way, title, help, warning, action }: Props) {
  const { leave } = useSession();
  const [isAsking, setIsAsking] = useState(false);
  return (
    <SettingsGroup title={title} help={help}>
      {isAsking
        ? (
          <>
            <Text ref={takeFocus} tabIndex={-1}>{warning}</Text>
            <ConfirmIdentity
              needsPassword={way === 'close'}
              action={action}
              isDestructive
              hasAutoFocus={false}
              onConfirm={async (proof) => {
                await SEND[way](proof);
                await leave();
              }}
              onCancel={() => setIsAsking(false)}
            />
          </>
        )
        : <HStack><Button label={action} onClick={() => setIsAsking(true)} /></HStack>}
    </SettingsGroup>
  );
}
