import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { STATE_TONES, STATES, suggestionAddress, SUGGESTIONS_ADDRESS, useSuggestions, type SuggestionListItem } from './suggestions';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const SHORT_WIDTH = 140;

/** The drafts of work that wait for a planner, and what became of the others. */
export default function SuggestionsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const state = oneOf(STATES, address.text('state'));
  const { data, error } = useSuggestions(state, address.page);
  const start = <Button label={t('suggestions.new')} href={`${SUGGESTIONS_ADDRESS}/new`} variant="primary" />;
  return (
    <Page title={t('suggestions.title')} actions={start}>
      <Text>{t('suggestions.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('locations.state')}
            placeholder={t('members.anyState')}
            options={STATES.map((value) => ({ value, label: t(`suggestions.states.${value}`) }))}
            value={state}
            onChange={(value) => address.change('state', value)}
            hasClear
          />
        )}
        none={t('suggestions.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<SuggestionListItem & Record<string, unknown>>
          aria-label={t('suggestions.title')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, title, kind }) => (
                <Link href={suggestionAddress(id)}>{title ?? t('suggestions.untitled', { kind: t(`suggestions.kinds.${kind}`) })}</Link>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: (item) => <HStack><Badge variant={STATE_TONES[item.state]} label={t(`suggestions.states.${item.state}`)} /></HStack>,
            },
            {
              key: 'draft', header: t('suggestions.draft'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ draft }) => <Text>{t(`suggestions.drafts.${draft}`)}</Text>,
            },
            {
              key: 'kind', header: t('suggestions.source'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`suggestions.kinds.${kind}`)}</Text>,
            },
            {
              key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ facilityName }) => <Text>{facilityName}</Text>,
            },
            {
              key: 'createdAt', header: t('workOrders.enteredAt'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
