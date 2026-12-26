import { useEffect, useEffectEvent } from 'react';
import type { ProcedureFault } from './faults';
import type { FileItem } from './procedureFiles';

/** The faults that end by themselves, when a file has passed its check or has come back. */
const FILE_FAULTS: readonly ProcedureFault['kind'][] = ['FileNotStored', 'FileNotClean'];

/**
 * Asks for the faults of the draft again as soon as the state of a file has changed, so that nobody waits for a fault that is over.
 * Unsaved changes hold that back, so it is done as soon as the last one is gone.
 */
export function useFreshFaults(files: FileItem[] | undefined, faults: ProcedureFault[], isUnsaved: boolean, readAgain: () => void) {
  const states = files?.map(({ id, scanState }) => `${id} ${scanState}`).join();
  const check = useEffectEvent(() => {
    if (!isUnsaved && states !== undefined && faults.some(({ kind }) => FILE_FAULTS.includes(kind))) {
      readAgain();
    }
  });
  useEffect(() => { check(); }, [states, isUnsaved]);
}
