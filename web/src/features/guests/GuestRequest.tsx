import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { focusFirstWrong, isFieldError } from '../../shell/useForm';
import { placeName } from '../assets/assets';
import { fileBody, IMAGE_TYPES, MAX_FILE_SIZE, useFileSize } from '../files/files';
import { useWrongEntries } from '../maintenance/schedule';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { FormFields } from '../requestCatalog/FormFields';
import { evaluate, keepFitting, toAnsweredFields, toRequestAnswer, visibleAnswers, type Answers } from '../requestCatalog/answers';
import { iconOf } from '../requestCatalog/icons';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { GuestReceipt } from './GuestReceipt';
import { guestPlace, newSendKey, type GuestPlace, type GuestReceipt as Receipt, type GuestService } from './guests';

/** Why the form is not the one from before, with the labels of the fields whose answer did not fit any more. */
type Notice = { kind: 'changed'; lost: string[] } | { kind: 'switched'; lost: string[] } | { kind: 'gone' };
type Refusals = Readonly<Record<string, string>>;
type Step = 'service' | 'form' | 'summary';

const ANSWER = 'answers.';
const NO_REFUSALS: Refusals = {};
/** The limit of the server for photos that belong to no field. */
const MOST_PHOTOS = 5;
/** The service has a newer form, or the link does not offer it any more. */
const isOutdated = (error: unknown) => error instanceof ApiError && 'definitionVersionId' in error.fields;

/** Answers that say nothing about an earlier try with the same key. */
const SAYS_NOTHING = new Set(['rate_limited', 'idempotency.mismatch']);

/** A request without an account: the service, its form, a summary, and one request in the end. */
export function GuestRequest({ code, place }: { code: string; place: GuestPlace }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const size = useFileSize();
  const [sendKey, setSendKey] = useState(newSendKey);
  const [service, setService] = useState<GuestService | null>(null);
  const [step, setStep] = useState<Step>('service');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [answers, setAnswers] = useState<Answers>({});
  const [photos, setPhotos] = useState<File[]>([]);
  const [refusals, setRefusals] = useState(NO_REFUSALS);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [isChecked, setIsChecked] = useState(false);
  /** Whether a try got no answer. It may have arrived, so nothing changes until the server has answered the same request. */
  const [isOpen, setIsOpen] = useState(false);
  const [receipt, setReceipt] = useState<Receipt | null>(null);
  const wrong = useWrongEntries();
  // Each step leads the focus to its own heading, and a refused form to its first wrong field.
  const [visit, setVisit] = useState(0);
  const [refused, setRefused] = useState(0);
  const heading = useFocusOnVisit(visit);
  const root = useRef<HTMLDivElement>(null);
  // A file is sent once, however often the request is tried.
  const sentFiles = useRef(new Map<File, string>());

  useEffect(() => {
    if (refused > 0) {
      focusFirstWrong(root.current);
    }
  }, [refused]);

  const states = service ? evaluate(service.definition, answers) : [];
  const given = visibleAnswers(states, answers);
  const show = (next: Step) => {
    setStep(next);
    setVisit((count) => count + 1);
  };
  const refuse = (found: Refusals) => {
    setRefusals(found);
    setStep('form');
    setRefused((count) => count + 1);
  };

  /** Goes on with a form. What was typed stays as far as it fits. */
  const goOn = (next: GuestService) => {
    const lost = service ? keepFitting(service.definition, next.definition, answers).lost : [];
    if (service && service.versionId !== next.versionId) {
      setAnswers((current) => keepFitting(service.definition, next.definition, current).kept);
    }

    setTitle((current) => (current === '' || current === service?.title ? next.title : current));
    setRefusals(NO_REFUSALS);
    setService(next);
    show('form');
    return lost;
  };

  const renew = useMutation({
    mutationFn: async (before: GuestService) => {
      const newest = await client.fetchQuery({ ...guestPlace(code), staleTime: 0 });
      const next = newest.services.find((item) => item.id === before.id);
      if (next) {
        setNotice({ kind: 'changed', lost: goOn(next) });
      } else {
        setNotice({ kind: 'gone' });
        show('service');
      }
    },
  });

  const send = useMutation({
    mutationFn: async (what: GuestService) => {
      for (const file of [...given.flatMap(({ answer }) => answer.file ?? []), ...photos]) {
        if (!sentFiles.current.has(file)) {
          const { headers, ...body } = fileBody(file);
          const { id } = await unwrap(api.POST('/api/v1/guest/requests/photos', {
            params: { query: { name: file.name }, header: { 'X-Guest-Code': code, 'X-Guest-Send-Key': sendKey } }, headers, ...body,
          }));
          sentFiles.current.set(file, id);
        }
      }

      try {
        setReceipt(await unwrap(api.POST('/api/v1/guest/requests', {
          body: {
            code,
            sendKey,
            definitionVersionId: what.versionId,
            title: title.trim(),
            description: description.trim(),
            answers: given.map(({ fieldId, answer }) => toRequestAnswer(fieldId, answer, answer.file && sentFiles.current.get(answer.file))),
            photoIds: photos.flatMap((file) => sentFiles.current.get(file) ?? []),
          },
        })));
      } catch (error) {
        if (isPassing(error)) {
          setIsOpen(true);
        } else if (error instanceof ApiError && !SAYS_NOTHING.has(error.code)) {
          // The server looks for the same request first, so it had not taken it before.
          setIsOpen(false);
        }

        throw error;
      }
    },
    onError: (error, before) => {
      if (isOutdated(error)) {
        renew.mutate(before);
        return;
      }

      if (!(error instanceof ApiError)) {
        return;
      }

      const found = Object.entries(error.fields).map(([name, [fault]]) => [
        name.startsWith(ANSWER) ? name.slice(ANSWER.length) : name,
        t(`fieldError.${isFieldError(fault) ? fault : 'invalid'}`),
      ] as const);
      if (found.length > 0) {
        // The server may have given up a file, so the next try sends all of them again.
        sentFiles.current.clear();
        refuse(Object.fromEntries(found));
      }
    },
  });

  const another = () => {
    sentFiles.current.clear();
    setSendKey(newSendKey());
    setService(null);
    setTitle('');
    setDescription('');
    setAnswers({});
    setPhotos([]);
    setRefusals(NO_REFUSALS);
    setNotice(null);
    setIsChecked(false);
    setIsOpen(false);
    setReceipt(null);
    send.reset();
    show('service');
  };
  const drop = (name: string) => setRefusals(({ [name]: _corrected, ...others }) => others);
  const watch = (name: string) => (error: object | null) => {
    wrong.watch(name)(error);
    if (!error) {
      drop(name);
    }
  };
  const statusOf = (name: string, value?: string): { status?: { type: 'error'; message: string } } => {
    const message = isChecked && value?.trim() === '' ? t('fieldError.required') : refusals[name];
    return message ? { status: { type: 'error', message } } : {};
  };
  const check = () => {
    setIsChecked(true);
    const names = wrong.names();
    setRefusals((current) => ({ ...current, ...Object.fromEntries(names.map((name) => [name, t('fieldError.invalid')])) }));
    if (names.length > 0 || states.some(({ isVisible, fault }) => isVisible && fault) || !title.trim() || !description.trim()) {
      setRefused((count) => count + 1);
    } else {
      show('summary');
    }
  };

  if (receipt) {
    return <GuestReceipt receipt={receipt} onAnother={another} />;
  }

  const isBusy = send.isPending || renew.isPending;
  const failed = renew.isError ? renew.variables : null;
  const hasEntries = description.trim() !== '' || photos.length > 0 || Object.keys(answers).length > 0
    || (service !== null && title.trim() !== service.title);
  return (
    <VStack gap={5} hAlign="stretch" ref={root}>
      <UnsavedChanges isUnsaved={hasEntries} />
      <VStack gap={1}>
        <Text weight="semibold">{place.organizationName}</Text>
        <Text>{placeName(place.place)}</Text>
      </VStack>
      {notice?.kind === 'switched' && (
        <Banner role="status" status="info" container="card" title={t('requests.entriesLost', { fields: notice.lost.join(', ') })} />
      )}
      {(notice?.kind === 'changed' || notice?.kind === 'gone') && (
        <Banner
          role="alert" status="warning" container="card"
          title={t(notice.kind === 'gone' ? 'requests.serviceGone' : 'requests.formChanged')}
          {...(notice.kind === 'changed' && notice.lost.length > 0 && {
            description: t('requests.entriesLost', { fields: notice.lost.join(', ') }),
          })}
        />
      )}
      <ProblemBanner
        error={renew.error ?? (isOutdated(send.error) ? null : send.error)}
        endContent={failed && <Button label={t('common.retry')} onClick={() => renew.mutate(failed)} />}
      />
      {step === 'service' && (
        <VStack gap={3}>
          <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('guests.chooseService')}</Heading>
          {place.services.length === 0 && <Text role="status">{t('guests.noService')}</Text>}
          {place.services.length > 0 && (
            <List aria-label={t('requests.services')} hasDividers>
              {place.services.map((item) => (
                <ListItem
                  key={item.versionId}
                  label={item.title}
                  description={item.description && <Text type="supporting">{item.description}</Text>}
                  startContent={<Icon icon={iconOf(item.icon)} />}
                  onClick={() => {
                    const lost = goOn(item);
                    setNotice(lost.length > 0 ? { kind: 'switched', lost } : null);
                  }}
                />
              ))}
            </List>
          )}
        </VStack>
      )}
      {service && step === 'form' && (
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            check();
          }}
        >
          <VStack gap={5} hAlign="stretch">
            <VStack gap={2}>
              <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{service.title}</Heading>
              {service.description && <Text>{service.description}</Text>}
              <HStack><Button label={t('requests.otherService')} variant="ghost" onClick={() => show('service')} /></HStack>
            </VStack>
            <TextInput
              label={t('requests.subject')} value={title} isRequired {...statusOf('title', title)}
              onChange={(next) => {
                setTitle(next);
                drop('title');
              }}
            />
            <TextArea
              label={t('requests.description')} description={t('guests.noPersonalData')} value={description} isRequired
              {...statusOf('description', description)}
              onChange={(next) => {
                setDescription(next);
                drop('description');
              }}
            />
            <FormFields
              definition={service.definition} states={states} answers={answers} isChecked={isChecked} refusals={refusals}
              onChange={(next, fieldId) => {
                setAnswers(next);
                drop(fieldId);
              }}
              watch={watch}
            />
            <FileInput
              label={t('requests.photos')} description={t('guests.photoHelp', { size: size(MAX_FILE_SIZE) })}
              accept={IMAGE_TYPES} maxSize={MAX_FILE_SIZE} isMultiple maxFiles={MOST_PHOTOS} value={photos} {...statusOf('photoIds')}
              onChange={(next) => {
                setPhotos([next ?? []].flat());
                drop('photoIds');
              }}
            />
            <Button type="submit" variant="primary" size="lg" label={t('common.continue')} />
          </VStack>
        </form>
      )}
      {service && step === 'summary' && (
        <VStack gap={5} hAlign="stretch">
          <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('requests.summary')}</Heading>
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('requests.service')}>{service.title}</MetadataListItem>
            <MetadataListItem label={t('requests.subject')}>{title}</MetadataListItem>
            <MetadataListItem label={t('requests.description')}>
              <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{description}</Text>
            </MetadataListItem>
            {photos.length > 0 && (
              <MetadataListItem label={t('requests.photos')}>{photos.map(({ name }) => name).join(', ')}</MetadataListItem>
            )}
          </MetadataList>
          <FormAnswers fields={toAnsweredFields(service.definition, given)} />
          {isOpen && !isBusy && <Text role="status">{t('guests.sendAgain')}</Text>}
          <VStack gap={2} hAlign="stretch">
            <Button
              variant="primary" size="lg" label={t('requests.send')} isLoading={send.isPending} isDisabled={renew.isPending}
              onClick={() => {
                setNotice(null);
                send.mutate(service);
              }}
            />
            <Button
              label={t('requests.change')} isDisabled={isBusy || isOpen}
              onClick={() => {
                send.reset();
                show('form');
              }}
            />
          </VStack>
        </VStack>
      )}
    </VStack>
  );
}
