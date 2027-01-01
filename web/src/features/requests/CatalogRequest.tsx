import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FocusEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { sendOnce } from '../../api/sendOnce';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { focusFirstWrong, isFieldError } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { RecordedWordsField } from '../assistance/RecordedWordsField';
import { withWords, type RecordedWords } from '../assistance/recording';
import { CreationConditions } from '../fieldRules/CreationConditions';
import { useCreationConditions } from '../fieldRules/creation';
import { fileBody } from '../files/files';
import { useWrongEntries } from '../maintenance/schedule';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { FormFields } from '../requestCatalog/FormFields';
import { evaluate, keepFitting, toAnsweredFields, toRequestAnswer, visibleAnswers, type Answers } from '../requestCatalog/answers';
import type { FormDefinition } from '../requestCatalog/form';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { RequestPlace } from './RequestPlace';
import { ServiceChooser } from './ServiceChooser';
import { readCatalog, readForm, useRefreshCatalog, type CatalogService } from './catalog';
import { whereOf, type Draft } from './place';
import { requestAddress, REQUESTS_ADDRESS, SUBJECTS, useRefreshRequests } from './requests';

interface Chosen { service: CatalogService; versionId: string; definition: FormDefinition }
/** Why the form is not the one from before, with the labels of the fields whose answer did not fit any more. */
type Notice = { kind: 'changed'; lost: string[] } | { kind: 'gone' };
type Refusals = Readonly<Record<string, string>>;

const ANSWER = 'answers.';
/** After these answers the person needs the form as it is now. */
const OUTDATED = new Set(['request_definition.changed', 'request_definition.archived']);
/** A service that was archived or moved to another category is refused as a target that does not fit. */
const WRONG_TARGET = 'work_order.wrong_target';
const NO_REFUSALS: Refusals = {};

const isOutdated = (error: unknown) => error instanceof ApiError
  && (OUTDATED.has(error.code) || (error.code === WRONG_TARGET && ('definitionVersionId' in error.fields || 'categoryId' in error.fields)));

interface Props {
  draft: Draft;
  /** Whether the person comes back from the simple form. The focus then goes to the choice of the service. */
  isReturn: boolean;
  words: RecordedWords;
  onWithoutService: (draft: Pick<Draft, 'asset' | 'place' | 'description'>) => void;
}

/** A request with the form of a service: the place, the service, its form, a summary, and one request in the end. */
export function CatalogRequest({ draft, words, isReturn, onWithoutService }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const navigate = useNavigate();
  const refresh = useRefreshRequests();
  const refreshCatalog = useRefreshCatalog();
  const [asset, setAsset] = useState(draft.asset);
  const [place, setPlace] = useState(draft.place);
  const [chosen, setChosen] = useState<Chosen | null>(null);
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState(draft.description);
  const [answers, setAnswers] = useState<Answers>({});
  const [refusals, setRefusals] = useState(NO_REFUSALS);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [isChecked, setIsChecked] = useState(false);
  const [isSummary, setIsSummary] = useState(false);
  const [isLeaving, setIsLeaving] = useState(false);
  /** Whether the person is asked if the first request may have arrived. */
  const [isAsking, setIsAsking] = useState(false);
  const creation = useCreationConditions(null);
  const wrong = useWrongEntries();
  // Each step leads the focus to its own heading, and a refused form to its first wrong field.
  const [visit, setVisit] = useState(isReturn ? 1 : 0);
  const [refused, setRefused] = useState(0);
  const heading = useFocusOnVisit(visit);
  const root = useRef<HTMLDivElement>(null);
  const bar = useRef<HTMLDivElement>(null);
  // A file is sent once, however often the request is tried.
  const sentFiles = useRef(new Map<File, string>());
  /** The requests that were sent without an answer. Each of them may have arrived. */
  const unanswered = useRef(new Set<string>());
  /** The facility that is chosen now. An answer for another one comes too late. */
  const facility = useRef(draft.place?.facilityId);

  useEffect(() => {
    if (refused > 0) {
      focusFirstWrong(root.current);
    }
  }, [refused]);

  const states = chosen ? evaluate(chosen.definition, answers) : [];
  const given = visibleAnswers(states, answers);
  const hasEntries = Object.keys(answers).length > 0 || words.sound !== null || description.trim() !== ''
    || (chosen !== null && title.trim() !== chosen.service.title);

  const show = (next: Chosen) => {
    setChosen(next);
    setIsSummary(false);
    setVisit((count) => count + 1);
  };
  const forget = () => {
    setChosen(null);
    // The recording stays, so its words stay too.
    setDescription(words.transcript.data?.text ?? '');
    setAnswers({});
    setRefusals(NO_REFUSALS);
    setIsChecked(false);
    setIsSummary(false);
    setVisit((count) => count + 1);
  };

  const choose = useMutation({
    mutationFn: async ({ service, facilityId }: { service: CatalogService; facilityId: string }) => {
      const { versionId, definition } = await readForm(orgId, facilityId, service);
      if (facility.current !== facilityId) {
        return;
      }

      setNotice(null);
      setTitle(service.title);
      show({ service, versionId, definition });
    },
    // The list may be older than the service.
    onError: refreshCatalog,
  });

  /** Takes over the form that is open at the facility now, with the entries that still fit it. */
  const renew = useMutation({
    mutationFn: async ({ before, facilityId }: { before: Chosen; facilityId: string }) => {
      const service = (await readCatalog(orgId, facilityId)).services.find(({ id }) => id === before.service.id);
      if (facility.current !== facilityId) {
        return;
      }

      if (!service) {
        forget();
        setNotice({ kind: 'gone' });
        return;
      }

      if (service.number !== before.service.number || service.categoryId !== before.service.categoryId) {
        const { versionId, definition } = await readForm(orgId, facilityId, service);
        if (facility.current !== facilityId) {
          return;
        }

        const { lost } = keepFitting(before.definition, definition, answers);
        // The person may have gone on typing in the meantime.
        setAnswers((current) => keepFitting(before.definition, definition, current).kept);
        setTitle((current) => (current === before.service.title ? service.title : current));
        setRefusals(NO_REFUSALS);
        setNotice({ kind: 'changed', lost });
        show({ service, versionId, definition });
      }
    },
  });

  /** Without the proof: a new measurement must not make a second request out of a repeated try. */
  const bodyOf = ({ service, versionId }: Chosen) => ({
    ...whereOf(asset, place),
    categoryId: service.categoryId,
    title: title.trim(),
    description: description.trim(),
    definitionVersionId: versionId,
    answers: given.map(({ fieldId, answer }) => toRequestAnswer(fieldId, answer, answer.file && sentFiles.current.get(answer.file))),
  });
  const send = useMutation({
    mutationFn: async (what: Chosen) => {
      for (const { answer: { file } } of given) {
        if (file && !sentFiles.current.has(file)) {
          const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/request-catalog/files', {
            params: { path: { orgId }, query: { name: file.name } }, ...fileBody(file),
          }));
          sentFiles.current.set(file, id);
        }
      }

      const recordingId = await words.keep(what.service.categoryId);
      const body = bodyOf(what);
      const text = JSON.stringify(body);
      // After a repeated try the server only says that the request is there. The list shows it then.
      let address = REQUESTS_ADDRESS;
      try {
        await sendOnce([orgId, body, recordingId], async (headers) => {
          const { id } = await words.send({ ...body, ...creation.body }, recordingId, headers);
          address = requestAddress(id);
        });
      } catch (error) {
        if (isPassing(error)) {
          unanswered.current.add(text);
        } else if (isOutdated(error) || (error instanceof ApiError && Object.keys(error.fields).length > 0)) {
          // The server has judged the content, so it had not taken the same request before.
          unanswered.current.delete(text);
        }

        throw error;
      }

      await refresh();
      await navigate(address, { replace: true });
    },
    onError: (error, before) => {
      if (!(error instanceof ApiError)) {
        return;
      }

      if (isOutdated(error) && place) {
        renew.mutate({ before, facilityId: place.facilityId });
        return;
      }

      const found = Object.entries(error.fields).map(([name, [code]]) => {
        const id = name.startsWith(ANSWER) ? name.slice(ANSWER.length) : name;
        return [id, t(`fieldError.${isFieldError(code) ? code : 'invalid'}`)] as const;
      });
      if (found.length > 0) {
        // The server may have given up a file, so the next try sends it again.
        found.forEach(([id]) => answers[id]?.file && sentFiles.current.delete(answers[id].file));
        setRefusals(Object.fromEntries(found));
        setIsSummary(false);
        if (found.every(([id]) => creation.conditions.some((condition) => condition.id === id))) {
          // A condition has no input that could be marked as wrong.
          setVisit((count) => count + 1);
        } else {
          setRefused((count) => count + 1);
        }
      }
    },
  });

  const leave = () => {
    setIsLeaving(false);
    setNotice(null);
    renew.reset();
    send.reset();
    forget();
  };
  const drop = (name: string) => setRefusals(({ [name]: _corrected, ...others }) => others);
  const watch = (name: string) => (error: object | null) => {
    wrong.watch(name)(error);
    if (!error) {
      drop(name);
    }
  };
  const missing = (value: string) => (isChecked && !value.trim() ? t('fieldError.required') : undefined);
  const statusOf = (name: string, value: string): { status?: { type: 'error'; message: string } } => {
    const message = missing(value) ?? refusals[name];
    return message ? { status: { type: 'error', message } } : {};
  };
  const check = () => {
    renew.reset();
    setIsChecked(true);
    const names = wrong.names();
    setRefusals((current) => ({ ...current, ...Object.fromEntries(names.map((name) => [name, t('fieldError.invalid')])) }));
    if (names.length > 0 || states.some(({ isVisible, fault }) => isVisible && fault) || !place || !title.trim() || !description.trim()) {
      setRefused((count) => count + 1);
      return;
    }

    setIsSummary(true);
    setVisit((count) => count + 1);
  };
  /** The bar stays at the lower edge. An input that gets the focus behind it is moved to where it can be seen. */
  const uncover = ({ target }: FocusEvent<HTMLElement>) => {
    if (bar.current && !bar.current.contains(target) && target.getBoundingClientRect().bottom > bar.current.getBoundingClientRect().top) {
      target.scrollIntoView({ block: 'center' });
    }
  };
  const sendNow = (what: Chosen) => {
    setIsAsking(false);
    setNotice(null);
    renew.reset();
    send.mutate(what);
  };
  /** The same content can be sent again at any time. Changed content would become a second request. */
  const trySend = (what: Chosen) => {
    if (unanswered.current.size > 0 && !unanswered.current.has(JSON.stringify(bodyOf(what)))) {
      setIsAsking(true);
    } else {
      sendNow(what);
    }
  };
  const isBusy = choose.isPending || renew.isPending || send.isPending;
  const failure = renew.error ?? choose.error ?? (isOutdated(send.error) && (renew.isPending || notice) ? null : send.error);
  const failed = renew.isError ? renew.variables : null;
  return (
    <VStack gap={6} ref={root}>
      <UnsavedChanges isUnsaved={hasEntries && !send.isPending} subjects={SUBJECTS} />
      {notice && (
        <Banner
          role="alert" status="warning" container="card"
          title={t(notice.kind === 'gone' ? 'requests.serviceGone' : 'requests.formChanged')}
          {...(notice.kind === 'changed' && notice.lost.length > 0 && {
            description: t('requests.entriesLost', { fields: notice.lost.join(', ') }),
          })}
        />
      )}
      <ProblemBanner
        error={failure}
        endContent={failed && <Button label={t('common.retry')} onClick={() => renew.mutate(failed)} />}
      />
      <Unconfirmed error={send.error} />
      {!isSummary && (
        <RequestPlace
          asset={asset}
          onOtherPlace={() => setAsset(null)}
          place={place}
          onPlace={(next) => {
            setPlace(next);
            facility.current = next?.facilityId;
            drop('locationId');
            choose.reset();
            // Another facility may offer the service in another way, or not at all.
            if (chosen && next && next.facilityId !== place?.facilityId) {
              renew.mutate({ before: chosen, facilityId: next.facilityId });
            } else if (!next) {
              renew.reset();
            }
          }}
          status={statusOf('locationId', place?.id ?? '').status}
        />
      )}
      {!chosen && place && (
        <ServiceChooser
          facilityId={place.facilityId}
          heading={heading}
          isDisabled={isBusy}
          onChoose={(service) => {
            renew.reset();
            send.reset();
            choose.mutate({ service, facilityId: place.facilityId });
          }}
          onWithoutService={() => onWithoutService({ asset, place, description })}
        />
      )}
      {chosen && !isSummary && (
        <form
          noValidate
          onFocus={uncover}
          onSubmit={(event) => {
            event.preventDefault();
            check();
          }}
        >
          <VStack gap={5}>
            <VStack gap={2}>
              <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{chosen.service.title}</Heading>
              {chosen.service.description && <Text>{chosen.service.description}</Text>}
              <HStack>
                <Button
                  label={t('requests.otherService')} variant="ghost" isDisabled={isBusy}
                  onClick={() => {
                    if (hasEntries) {
                      setIsLeaving(true);
                    } else {
                      leave();
                    }
                  }}
                />
              </HStack>
            </VStack>
            <TextInput
              label={t('requests.subject')} value={title} isRequired {...statusOf('title', title)}
              onChange={(next) => {
                setTitle(next);
                drop('title');
              }}
            />
            <RecordedWordsField
              words={words} categoryId={chosen.service.categoryId} needsCategory
              onWords={(text) => {
                setDescription(withWords(description, text));
                drop('description');
              }}
            />
            <TextArea
              label={t('requests.description')} value={description} isRequired {...statusOf('description', description)}
              onChange={(next) => {
                setDescription(next);
                drop('description');
              }}
            />
            <FormFields
              definition={chosen.definition} states={states} answers={answers} isChecked={isChecked} refusals={refusals}
              onChange={(next, fieldId) => {
                setAnswers(next);
                drop(fieldId);
              }}
              watch={watch}
            />
            <CreationConditions creation={creation} error={send.error} />
            <HStack ref={bar} paddingBlock={3} style={{ position: 'sticky', bottom: 0, background: 'var(--color-background-surface)' }}>
              <Button type="submit" variant="primary" label={t('common.continue')} isDisabled={isBusy} />
            </HStack>
          </VStack>
        </form>
      )}
      {chosen && isSummary && (
        <VStack gap={5}>
          <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('requests.summary')}</Heading>
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('requests.service')}>{chosen.service.title}</MetadataListItem>
            <MetadataListItem label={t('requests.place')}>{place?.label}</MetadataListItem>
            <MetadataListItem label={t('requests.subject')}>{title}</MetadataListItem>
            <MetadataListItem label={t('requests.description')}>
              <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{description}</Text>
            </MetadataListItem>
          </MetadataList>
          <FormAnswers fields={toAnsweredFields(chosen.definition, given)} />
          {isAsking && (
            <Banner
              role="alert" status="warning" container="card"
              title={t('requests.maybeSent')}
              endContent={(
                <HStack gap={3} wrap="wrap" vAlign="center">
                  <Link href={REQUESTS_ADDRESS} target="_blank">{t('requests.all')}</Link>
                  <Button label={t('requests.sendChanged')} onClick={() => sendNow(chosen)} />
                </HStack>
              )}
            />
          )}
          <HStack gap={2} wrap="wrap">
            <Button variant="primary" label={t('requests.send')} isLoading={send.isPending} isDisabled={renew.isPending} onClick={() => trySend(chosen)} />
            <Button
              label={t('requests.change')} isDisabled={isBusy}
              onClick={() => {
                // Its advice to send again is only true as long as nothing changes.
                send.reset();
                setIsAsking(false);
                setIsSummary(false);
                setVisit((count) => count + 1);
              }}
            />
          </HStack>
        </VStack>
      )}
      <AlertDialog
        isOpen={isLeaving}
        onOpenChange={setIsLeaving}
        title={t('requests.otherService')}
        description={t('requests.otherServiceQuestion')}
        actionLabel={t('requests.otherService')}
        cancelLabel={t('common.cancel')}
        onAction={leave}
      />
    </VStack>
  );
}
