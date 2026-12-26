import { CopyDialog } from './CopyDialog';
import { ProcedureDialog } from './ProcedureDialog';
import { StepDialog, type Step } from './StepDialog';
import type { ProcedureItem } from './procedures';

/** What a person has chosen to do with one procedure. */
export interface Choice {
  what: Step | 'copy' | 'details';
  procedure: ProcedureItem;
  /** The version to copy. Without it the draft is copied. */
  number?: number;
  /** Grows with every choice, so that the same action can be asked for again after a refusal. */
  visit: number;
}

/** The dialog of the chosen action. */
export function ProcedureAction({ choice: { what, procedure, number }, onDone, onClose }: { choice: Choice; onDone: (what: Choice['what']) => void; onClose: () => void }) {
  if (what === 'copy') {
    return <CopyDialog procedure={procedure} number={number ?? null} onClose={onClose} />;
  }

  return what === 'details'
    ? <ProcedureDialog procedure={procedure} onClose={onClose} />
    : <StepDialog step={what} procedure={procedure} onDone={() => onDone(what)} onClose={onClose} />;
}
