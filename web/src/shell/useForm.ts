import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import en from '../i18n/locales/en.json';

type FieldError = keyof typeof en.fieldError;
type Errors<K extends string> = Partial<Record<K, FieldError>>;

interface Options<K extends string> {
  initial: Record<K, string>;
  /** The fields that must not be empty. A function where that depends on the other values. */
  required?: readonly NoInfer<K>[] | ((values: Record<K, string>) => readonly NoInfer<K>[]);
  /** The names that the server uses, where they differ from those of the form. */
  serverNames?: Partial<Record<K, string>>;
  submit: (values: Record<K, string>) => Promise<unknown>;
}

export const isFieldError = (code: string | undefined): code is FieldError => code !== undefined && code in en.fieldError;

const textOf = <K extends string>(source: Partial<Record<K, string>>, name: K): string => source[name] ?? '';

/** A list of checkboxes has no state for a wrong answer, so its group carries `data-invalid`. */
const WRONG = '[aria-invalid="true"], [data-invalid]';
const CONTROL = 'input, select, textarea, button, [tabindex]';

/**
 * A picker with a chosen entry hides its input behind the button of the entry. In that input the first key could choose another entry
 * unseen, so the button stands for it. The button is the first one around the input.
 */
function visibleOf(control: HTMLElement): HTMLElement {
  if (control.tabIndex >= 0) {
    return control;
  }

  for (let around = control.parentElement; around && !around.matches('form'); around = around.parentElement) {
    const button = around.querySelector('button');
    if (button) {
      return button;
    }
  }

  return control;
}

/** Moves the focus to the first wrong field. A group of controls cannot take it, so its first control does. */
export function focusFirstWrong(root: HTMLElement | null) {
  const field = root?.querySelector<HTMLElement>(WRONG);
  const control = field?.matches(CONTROL) ? field : field?.querySelector<HTMLElement>(CONTROL);
  if (control) {
    visibleOf(control).focus();
  }
}

/** The values of a form with the errors of the browser and of the server beside the fields. */
export function useForm<K extends string>({ initial, required = [], serverNames = {}, submit }: Options<K>) {
  const { t } = useTranslation();
  const form = useRef<HTMLFormElement>(null);
  const [values, setValues] = useState(initial);
  const [errors, setErrors] = useState<Errors<K>>({});
  const [refusals, setRefusals] = useState(0);
  const mutation = useMutation({ mutationFn: submit });
  const mandatory: readonly K[] = typeof required === 'function' ? required(values) : required;
  // Fields that depend on another choice come later and have no value at first.
  const names = [...new Set([...Object.keys(values) as K[], ...mandatory])];

  // Only a refused form moves the focus. A person who corrects one field must not be taken to the next one.
  useEffect(() => {
    // A dialog can have pickers beside its form, because Enter in their search must not send it.
    focusFirstWrong(form.current?.closest('dialog') ?? form.current);
  }, [refusals]);

  const refuse = (found: Errors<K>) => {
    setErrors(found);
    setRefusals((count) => count + 1);
  };

  // An optional field that nobody touched has no value yet, but the server can refuse it all the same.
  const fromServer = (error: ApiError): Errors<K> => Object.fromEntries([...new Set([...names, ...Object.keys(error.fields) as K[]])].flatMap((name) => {
    const code = error.fields[serverNames[name] ?? name]?.[0];
    const key = code?.replaceAll('.', '_');
    return key === undefined ? [] : [[name, isFieldError(key) ? key : 'invalid']];
  })) as Errors<K>;

  const send = async () => {
    if (mutation.isPending) {
      return;
    }

    const empty = mandatory.filter((name) => textOf(values, name).trim() === '');
    mutation.reset();
    if (empty.length > 0) {
      refuse(Object.fromEntries(empty.map((name) => [name, 'required'])) as Errors<K>);
      return;
    }

    setErrors({});

    try {
      await mutation.mutateAsync(values);
    } catch (error) {
      // The banner shows every error. Those of single fields are shown there as well.
      if (error instanceof ApiError) {
        refuse(fromServer(error));
      }
    }
  };

  const set = (name: K, value: string) => {
    setValues((current) => ({ ...current, [name]: value }));
    setErrors(({ [name]: _solved, ...others }) => others as Errors<K>);
  };

  return {
    values,
    set,
    error: mutation.error,
    isPending: mutation.isPending,
    isDone: mutation.isSuccess,
    /** Whether something would be lost by leaving. While the form is being saved nothing is. */
    isUnsaved: !mutation.isPending && names.some((name) => textOf(values, name) !== textOf(initial, name)),
    formProps: {
      ref: form,
      noValidate: true,
      onSubmit: (event: SyntheticEvent) => {
        event.preventDefault();
        void send();
      },
    },
    /** Sends the values where the page has no form element. */
    send,
    clear: () => setValues(initial),
    /** Forgets the last answer, so its error or its success is not shown any more. */
    reset: mutation.reset,
    /** The properties of an input for one value. */
    field: (name: K) => {
      const error: FieldError | undefined = errors[name];
      return {
        htmlName: name as string,
        value: textOf(values, name),
        onChange: (value: string) => set(name, value),
        isRequired: mandatory.includes(name),
        ...(error && { status: { type: 'error' as const, message: t(`fieldError.${error}`) } }),
      };
    },
  };
}

export type Form<K extends string> = ReturnType<typeof useForm<K>>;
