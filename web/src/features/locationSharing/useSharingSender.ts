import { useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { ApiError } from '../../api/client';
import { accountKey } from '../../api/queries';
import { useVisible } from '../../shell/useVisible';
import { changeHere, useSharingHere } from './here';
import { sendPositions } from './sendPositions';
import { ownSharingKey } from './sharing';
import { useAfterEnd } from './useAfterEnd';

const UNAUTHENTICATED = 401;
const FORBIDDEN = 403;

/**
 * The only place of the app that sends positions. It works only while the person shares from this page and somebody can see the page. Leaving
 * the organization, signing out and closing the app end it, and it never starts again without the person.
 */
export function useSharingSender(orgId: string) {
  const client = useQueryClient();
  const { isSending, session, terms } = useSharingHere(orgId);
  const isVisible = useVisible();
  const sessionId = isSending && isVisible ? session?.id : undefined;
  const samplingSeconds = terms?.samplingSeconds;

  useEffect(() => {
    if (sessionId === undefined || samplingSeconds === undefined) {
      return undefined;
    }

    const refresh = () => client.invalidateQueries({ queryKey: ownSharingKey(orgId) });
    return sendPositions({
      orgId,
      samplingSeconds,
      onArrived: () => {
        changeHere(client, orgId, { problem: null, isLate: false });
        void refresh();
      },
      onLost: () => changeHere(client, orgId, { isLate: true }),
      onProblem: (problem) => changeHere(client, orgId, problem === 'denied' ? { problem, sessionId: null } : { problem }),
      onRefused: (error) => {
        const { status, code } = error instanceof ApiError ? error : { status: 0, code: 'unknown' };
        changeHere(client, orgId, { sessionId: null, refusal: code, isLate: false });
        void refresh();
        // The session or the membership may be over. The app must find that out now, and not at the next click.
        if (status === UNAUTHENTICATED || status === FORBIDDEN) {
          void client.invalidateQueries({ queryKey: accountKey });
        }
      },
    });
  }, [client, orgId, sessionId, samplingSeconds]);

  // The shift is over also when the server cannot be reached to say so.
  useAfterEnd(isSending && session ? session.endsAt : null, () => {
    changeHere(client, orgId, { sessionId: null });
    void client.invalidateQueries({ queryKey: ownSharingKey(orgId) });
  });

  useEffect(() => () => {
    changeHere(client, orgId, { sessionId: null });
  }, [client, orgId]);
}
