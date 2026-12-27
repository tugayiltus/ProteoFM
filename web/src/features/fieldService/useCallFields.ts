import { useState } from 'react';
import { ApiError } from '../../api/client';
import type { components } from '../../api/schema';
import { isFieldError } from '../../shell/useForm';
import { oneOf, type Entry } from '../assets/assets';
import { useNumberEntries } from '../fieldRules/useNumberEntries';
import { CALL_CHANNELS } from './fieldService';

type NewServiceCall = components['schemas']['NewServiceCall'];

const START = {
  channel: 'Phone', callerName: '', callerPhone: '', departmentId: '', documentNumber: '', placeNote: '', latitude: '', longitude: '',
};
export type CallField = keyof typeof START;

const NAMES = Object.keys(START) as CallField[];
const BAD_REQUEST = 400;
const refused = (fields: Record<string, string[]>) => new ApiError(BAD_REQUEST, 'validation.failed', fields);

/** What the server says about the point belongs to both numbers. */
const serverName = (name: CallField) => (name === 'latitude' || name === 'longitude' ? 'point' : name);

/** What a call adds to the work: who called, how, and where the person has to go. The form of the work sends both together. */
export function useCallFields() {
  const [values, setValues] = useState(START);
  const [department, setDepartment] = useState<Entry | null>(null);
  const [errors, setErrors] = useState<Partial<Record<CallField, string>>>({});
  const { watch, requireReadable } = useNumberEntries();
  const isFromDepartment = values.channel === 'Department';

  const set = (name: CallField, value: string) => {
    setValues((current) => ({ ...current, [name]: value }));
    // The two numbers make one point, so a correction of one of them answers for both.
    setErrors((current) => Object.fromEntries(Object.entries(current).filter(([key]) => serverName(key as CallField) !== serverName(name))));
  };

  /** Everything beside the work, or an error that names what is missing. */
  const read = (): Omit<NewServiceCall, 'work'> => {
    requireReadable();
    const { latitude, longitude } = values;
    const missing: CallField[] = [
      ...(values.callerName.trim() ? [] : ['callerName' as const]),
      ...(isFromDepartment && !values.departmentId ? ['departmentId' as const] : []),
      // One number alone is no point.
      ...(longitude && !latitude ? ['latitude' as const] : []),
      ...(latitude && !longitude ? ['longitude' as const] : []),
    ];
    if (missing.length > 0) {
      throw refused(Object.fromEntries(missing.map((name) => [name, ['required']])));
    }

    return {
      channel: oneOf(CALL_CHANNELS, values.channel) ?? 'Phone',
      callerName: values.callerName.trim(),
      callerPhone: values.callerPhone.trim() || null,
      departmentId: values.departmentId || null,
      documentNumber: values.documentNumber.trim() || null,
      placeNote: values.placeNote.trim() || null,
      point: latitude && longitude ? { latitude: Number(latitude), longitude: Number(longitude) } : null,
    };
  };

  return {
    values,
    set,
    department,
    chooseDepartment: (next: Entry | null) => {
      setDepartment(next);
      set('departmentId', next?.id ?? '');
    },
    isFromDepartment,
    watch,
    errors,
    isUnsaved: NAMES.some((name) => values[name] !== START[name]),
    /** Sends the call. What is wrong with its fields stands beside them, and the form shows the rest. */
    send: async (submit: (call: Omit<NewServiceCall, 'work'>) => Promise<unknown>) => {
      setErrors({});
      try {
        await submit(read());
      } catch (error) {
        if (error instanceof ApiError) {
          setErrors(Object.fromEntries(NAMES.flatMap((name) => {
            const code = (error.fields[name] ?? error.fields[serverName(name)])?.[0]?.replaceAll('.', '_');
            return code === undefined ? [] : [[name, isFieldError(code) ? code : 'invalid']];
          })));
        }

        throw error;
      }
    },
  };
}
