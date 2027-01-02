import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Done } from '../../shell/Done';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import { ProcedureAction, type Choice } from './ProcedureAction';
import { ProcedureDialog } from './ProcedureDialog';
import { ProcedureList } from './ProcedureList';
import { READY_FORMS_ADDRESS } from './gallery';
import { ProcedureBadge, Sector } from './labels';
import {
  canWriteProcedures, editProcedureAddress, FORMS_ADDRESS, procedureAddress, PROCEDURE_STATES, type ProcedureItem,
} from './procedures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const MENU_WIDTH = 72;

/** The library: the procedures of the organization with their states. Without the right to write it shows only published ones. */
export default function ProceduresPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const canWrite = canWriteProcedures(useSignedIn());
  const [isNew, setIsNew] = useState(false);
  const [choice, setChoice] = useState<Choice | null>(null);
  const [done, setDone] = useState<Choice['what'] | null>(null);
  const state = oneOf(PROCEDURE_STATES, address.text('state'));
  const isFiltered = ['search', 'state', 'sector', 'subSector', 'category', 'workType'].some((name) => address.text(name));
  const choose = (what: Choice['what'], procedure: ProcedureItem) => {
    setDone(null);
    setChoice((last) => ({ what, procedure, visit: (last?.visit ?? 0) + 1 }));
  };
  return (
    <Page
      title={t('procedures.title')}
      actions={(
        <>
          {canWrite && <Button label={t('procedures.new')} variant="primary" onClick={() => setIsNew(true)} />}
          <MoreActions
            items={[
              { label: t('procedures.readyForms'), href: READY_FORMS_ADDRESS },
              { label: t('procedures.forms'), href: FORMS_ADDRESS },
            ]}
          />
        </>
      )}
    >
      <Text type="supporting" color="secondary">{t(canWrite ? 'procedures.help' : 'procedures.readHelp')}</Text>
      {done === 'archive' && <Done text={t('procedures.step.archive.done')} />}
      {done === 'activate' && <Done text={t('procedures.step.activate.done')} />}
      {choice && (
        <ProcedureAction key={choice.visit} choice={choice} onDone={setDone} onClose={() => setChoice(null)} />
      )}
      <ProcedureList
        address={address}
        state={state}
        filters={(
          <Selector
            label={t('locations.state')}
            value={state}
            placeholder={t('procedures.anyState')}
            options={PROCEDURE_STATES.map((value) => ({ value, label: t(`procedures.state.${value}`) }))}
            onChange={(value) => address.change('state', value)}
            hasClear
          />
        )}
        none={t('procedures.none')}
        noneActions={canWrite && !isFiltered && <Link href={READY_FORMS_ADDRESS}>{t('procedures.startReady')}</Link>}
      >
        {(items) => (
          <RecordTable<ProcedureItem & Record<string, unknown>>
            aria-label={t('procedures.title')}
            idKey="id"
            data={items}
            columns={[
              {
                key: 'title', header: t('procedures.name'), width: proportional(2, { minWidth: TITLE_WIDTH }),
                renderCell: ({ id, title, code, origin }) => (
                  <VStack gap={0}>
                    <Link href={procedureAddress(id)}>{title}</Link>
                    <Text type="supporting" color="secondary">{code}</Text>
                    {origin && <Text type="supporting" color="secondary">{t('procedures.copiedFrom', { code: origin.code, number: origin.version })}</Text>}
                  </VStack>
                ),
              },
              {
                key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: (procedure) => <ProcedureBadge procedure={procedure} />,
              },
              {
                key: 'publishedNumber', header: t('procedures.version'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ publishedNumber }) => publishedNumber ?? '–',
              },
              {
                key: 'sector', header: t('procedures.sector'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: (procedure) => <Sector procedure={procedure} />,
              },
              {
                key: 'assetCategory', header: t('categories.category'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ assetCategory }) => assetCategory?.name ?? '–',
              },
              {
                key: 'workType', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ workType }) => (workType ? typeName(t, workType) : '–'),
              },
              ...(canWrite ? [{
                key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: MENU_WIDTH }),
                renderCell: (procedure: ProcedureItem) => (
                  <MoreMenu
                    label={t('people.actionsFor', { name: procedure.title })}
                    items={procedure.isActive
                      ? [
                        { label: t('procedures.editDraft'), onClick: () => void navigate(editProcedureAddress(procedure.id)) },
                        { label: t('procedures.copy'), onClick: () => choose('copy', procedure) },
                        { label: t('procedures.step.archive.action'), onClick: () => choose('archive', procedure) },
                      ]
                      : [
                        { label: t('procedures.copy'), onClick: () => choose('copy', procedure) },
                        { label: t('procedures.step.activate.action'), onClick: () => choose('activate', procedure) },
                      ]}
                  />
                ),
              }] : []),
            ]}
          />
        )}
      </ProcedureList>
      {isNew && <ProcedureDialog procedure={null} onClose={() => setIsNew(false)} />}
    </Page>
  );
}
