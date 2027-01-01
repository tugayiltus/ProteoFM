import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { oneOf } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import { FormLanguage } from './FormLanguage';
import { languageOf, LARGEST_PAGE, readyFormPath, useMarks, useReadyForms, type ReadyForm } from './gallery';
import { Sector } from './labels';
import { PROCEDURES_ADDRESS, SECTORS } from './procedures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 280;
const CELL_WIDTH = 140;

/** The forms that ship with the application. Everything that narrows the list stands in the address. */
export default function ReadyFormsPage() {
  const { t, i18n } = useTranslation();
  const address = useAddressFilter();
  const language = languageOf(address.text('language'), i18n.language);
  const sector = oneOf(SECTORS, address.text('sector'));
  const { optionsOf, isIncomplete } = useMarks(language, t);
  const { data, error } = useReadyForms({
    search: useDebounced(address.search),
    sector,
    subSector: address.text('subSector'),
    equipmentKind: address.text('equipmentKind'),
    workKind: address.text('workKind'),
    language,
    page: address.page,
  });
  const markFilter = (mark: Parameters<typeof optionsOf>[0], label: string, any: string) => {
    const value = address.text(mark);
    return (
      <Selector
        label={label}
        value={value}
        placeholder={any}
        options={optionsOf(mark, value)}
        onChange={(next) => address.change(mark, next)}
        hasClear
      />
    );
  };
  return (
    <Page title={t('procedures.readyForms')} actions={<Link href={PROCEDURES_ADDRESS}>{t('procedures.toLibrary')}</Link>}>
      <Text type="supporting" color="secondary">{t('procedures.readyFormsHelp')}</Text>
      {isIncomplete && <Text type="supporting" color="secondary">{t('procedures.marksIncomplete', { number: LARGEST_PAGE })}</Text>}
      <ListFrame
        address={address}
        searchLabel={t('procedures.searchReady')}
        filters={(
          <>
            <Selector
              label={t('procedures.sector')}
              value={sector}
              placeholder={t('procedures.anySector')}
              options={SECTORS.map((value) => ({ value, label: t(`procedures.sectors.${value}`) }))}
              onChange={(value) => address.change('sector', value)}
              hasClear
            />
            {markFilter('subSector', t('procedures.subSector'), t('procedures.anySubSector'))}
            {markFilter('equipmentKind', t('procedures.equipmentKind'), t('procedures.anyEquipmentKind'))}
            {markFilter('workKind', t('approvals.workType'), t('procedures.anyWorkType'))}
            <FormLanguage value={language} onChange={(value) => address.change('language', value)} />
          </>
        )}
        none={t('procedures.noReadyForms')}
        error={error}
        data={data}
      >
        <RecordTable<ReadyForm & Record<string, unknown>>
          aria-label={t('procedures.readyForms')}
          idKey="code"
          data={data?.items ?? []}
          columns={[
            {
              key: 'title', header: t('procedures.name'), width: proportional(3, { minWidth: TITLE_WIDTH }),
              renderCell: ({ code, title, description }) => (
                <VStack gap={0}>
                  <Link href={address.carryTo(readyFormPath(code), { language })}><span lang={language}>{title}</span></Link>
                  <Text type="supporting" color="secondary">{code}</Text>
                  <Text type="supporting"><span lang={language}>{description}</span></Text>
                </VStack>
              ),
            },
            {
              key: 'sector', header: t('procedures.sector'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (form) => <Sector procedure={{ sector: form.sector, subSector: form.subSector.name }} language={language} />,
            },
            {
              key: 'equipmentKind', header: t('procedures.equipmentKind'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ equipmentKind }) => <span lang={language}>{equipmentKind.name}</span>,
            },
            {
              key: 'workKind', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ workKind }) => typeName(t, { key: workKind, name: null }),
            },
            { key: 'version', header: t('procedures.version'), width: proportional(1, { minWidth: CELL_WIDTH }) },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
