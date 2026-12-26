import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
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
import { sendOnce } from '../../api/sendOnce';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { isFieldError } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { fileBody } from '../files/files';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { FormFields } from '../requestCatalog/FormFields';
import { evaluate, keepFitting, toAnsweredFields, toRequestAnswer, visibleAnswers, type Answers } from '../requestCatalog/answers';
import type { FormDefinition } from '../requestCatalog/form';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { RequestPlace } from './RequestPlace';
import { ServiceChooser } from './ServiceChooser';
import { readCatalog, readForm, useRefreshCatalog, type CatalogService } from './catalog';
import { placeOf, whereOf, type Place } from './place';
import { requestAddress, REQUESTS_ADDRESS, useRefreshRequests, type RequestAsset } from './requests';

interface Chosen { service: CatalogService; versionId: string; definition: FormDefinition }
/** Why the form is not the one from before, with the labels of the fields whose answer did not fit any more. */
type Notice = { kind: 'changed'; lost: string[] } | { kind: 'gone' };
type Refusals = Readonly<Record<string, string>>;

const ANSWER = 'answers.';
/** After these answers the person needs the form as it is now. */
const OUTDATED = new Set(['request_definition.changed', 'request_definition.archived']);
const NO_REFUSALS: Refusals = {};

interface Props {
  scanned: RequestAsset | null;
  onWithoutService: (asset: RequestAsset | null, place: Place | null) => void;
}

/** A request with the form of a service: the place, the service, its form, a summary, and one request in the end. */
export function CatalogRequest({ scanned, onWithoutService }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const navigate = useNavigate();
  const refresh = useRefreshRequests();
  const refreshCatalog = useRefreshCatalog();
  const [asset, setAsset] = useState(scanned);
  const [place, setPlace] = useState<Place | null>(scanned && placeOf(scanned));
  const [chosen, setChosen] = useState<Chosen | null>(null);
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [answers, setAnswers] = useState<Answers>({});
  const [refusals, setRefusals] = useState(NO_REFUSALS);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [isChecked, setIsChecked] = useState(false);
  const [isSummary, setIsSummary] = useState(false);
  const [isLeaving, setIsLeaving] = useState(false);
  // Each step leads the focus to its own heading, and a refused form to its first wrong field.
  const [visit, setVisit] = useState(0);
  const [refused, setRefused] = useState(0);
  const heading = useFocusOnVisit(visit);
  const root = useRef<HTMLDivElement>(null);
  const bar = useRef<HTMLDivElement>(null);
  // A file is sent once, however often the request is tried.
  const sentFiles = useRef(new Map<File, string>());

  useEffect(() => {
    if (refused > 0) {
      root.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [refused]);

  const states = chosen ? evaluate(chosen.definition, answers) : [];
  const given = visibleAnswers(states, answers);
  const hasEntries = Object.keys(answers).length > 0 || description.trim() !== '';

  const show = (next: Chosen) => {
    setChosen(next);
    setIsSummary(false);
    setVisit((count) => count + 1);
  };
  const forget = () => {
    setChosen(null);
    setAnswers({});
    setRefusals(NO_REFUSALS);
    setIsChecked(false);
    setIsSummary(false);
  };

  const choose = useMutation({
    mutationFn: async ({ service, facilityId }: { service: CatalogService; facilityId: string }) => {
      const { versionId, definition } = await readForm(orgId, facilityId, service);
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
      if (!service) {
        forget();
        setNotice({ kind: 'gone' });
        return;
      }

      if (service.number !== before.service.number) {
        const { versionId, definition } = await readForm(orgId, facilityId, service);
        const { lost } = keepFitting(before.definition, definition, answers);
        // The person may have gone on typing in the meantime.
        setAnswers((current) => keepFitting(before.definition, definition, current).kept);
        setRefusals(NO_REFUSALS);
        setNotice({ kind: 'changed', lost });
        show({ service, versionId, definition });
      }
    },
  });

  const send = useMutation({
    mutationFn: async ({ service, versionId }: Chosen) => {
      const sent = [];
      for (const { fieldId, answer } of given) {
        const { file } = answer;
        if (file && !sentFiles.current.has(file)) {
          const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/request-catalog/files', {
            params: { path: { orgId }, query: { name: file.name } }, ...fileBody(file),
          }));
          sentFiles.current.set(file, id);
        }

        sent.push(toRequestAnswer(fieldId, answer, file && sentFiles.current.get(file)));
      }

      const body = {
        ...whereOf(asset, place),
        categoryId: service.categoryId,
        title: title.trim(),
        description: description.trim(),
        definitionVersionId: versionId,
        answers: sent,
      };
      // After a repeated try the server only says that the request is there. The list shows it then.
      let address = REQUESTS_ADDRESS;
      await sendOnce([orgId, body], async (headers) => {
        const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/requests', { params: { path: { orgId } }, body, headers }));
        address = requestAddress(id);
      });
      await refresh();
      await navigate(address, { replace: true });
    },
    onError: (error, before) => {
      if (!(error instanceof ApiError)) {
        return;
      }

      if (OUTDATED.has(error.code) && place) {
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
        setRefused((count) => count + 1);
      }
    },
  });

  const drop = (name: string) => setRefusals(({ [name]: _corrected, ...others }) => others);
  const missing = (value: string) => (isChecked && !value.trim() ? t('fieldError.required') : undefined);
  const statusOf = (name: string, value: string): { status?: { type: 'error'; message: string } } => {
    const message = missing(value) ?? refusals[name];
    return message ? { status: { type: 'error', message } } : {};
  };
  const check = () => {
    setIsChecked(true);
    if (states.some(({ isVisible, fault }) => isVisible && fault) || !place || !title.trim() || !description.trim()) {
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
  const isBusy = choose.isPending || renew.isPending || send.isPending;
  const failure = renew.error ?? choose.error ?? (send.error instanceof ApiError && OUTDATED.has(send.error.code) ? null : send.error);
  return (
    <VStack gap={6} ref={root}>
      <UnsavedChanges isUnsaved={Boolean(chosen) && hasEntries && !send.isPending} />
      {notice && (
        <Banner
          role="alert" status="warning" container="card"
          title={t(notice.kind === 'gone' ? 'requests.serviceGone' : 'requests.formChanged')}
          {...(notice.kind === 'changed' && notice.lost.length > 0 && {
            description: t('requests.entriesLost', { fields: notice.lost.join(', ') }),
          })}
        />
      )}
      <ProblemBanner error={failure} />
      <Unconfirmed error={send.error} />
      {!isSummary && (
        <RequestPlace
          asset={asset}
          onOtherPlace={() => setAsset(null)}
          place={place}
          onPlace={(next) => {
            setPlace(next);
            drop('locationId');
            // Another facility may offer the service in another way, or not at all.
            if (chosen && next && next.facilityId !== place?.facilityId) {
              renew.mutate({ before: chosen, facilityId: next.facilityId });
            }
          }}
          status={statusOf('locationId', place?.id ?? '').status}
        />
      )}
      {!chosen && place && (
        <ServiceChooser
          facilityId={place.facilityId}
          isDisabled={isBusy}
          onChoose={(service) => choose.mutate({ service, facilityId: place.facilityId })}
          onWithoutService={() => onWithoutService(asset, place)}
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
                  onClick={() => (hasEntries ? setIsLeaving(true) : forget())}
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
            />
            <HStack ref={bar} paddingBlock={3} style={{ position: 'sticky', bottom: 0, background: 'var(--color-background-surface)' }}>
              <Button type="submit" variant="primary" label={t('common.continue')} isDisabled={isBusy} />
            </HStack>
          </VStack>
        </form>
      )}
      {chosen && isSummary && (
        <VStack gap={5}>
          <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('requests.summary')}</Heading>
          <MetadataList>
            <MetadataListItem label={t('requests.service')}>{chosen.service.title}</MetadataListItem>
            <MetadataListItem label={t('requests.place')}>{place?.label}</MetadataListItem>
            <MetadataListItem label={t('requests.subject')}>{title}</MetadataListItem>
            <MetadataListItem label={t('requests.description')}>{description}</MetadataListItem>
          </MetadataList>
          <FormAnswers fields={toAnsweredFields(chosen.definition, given)} />
          <HStack gap={2} wrap="wrap">
            <Button variant="primary" label={t('requests.send')} isLoading={send.isPending} isDisabled={renew.isPending} onClick={() => send.mutate(chosen)} />
            <Button
              label={t('requests.change')} isDisabled={isBusy}
              onClick={() => {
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
        onAction={() => {
          setIsLeaving(false);
          setNotice(null);
          forget();
        }}
      />
    </VStack>
  );
}
