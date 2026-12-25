import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useCallback, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import type { WorkOrderTemplateItem } from './templates';

type Choice = Entry & { template: WorkOrderTemplateItem };

/** Fills the form from a template. It asks first when that would replace something. */
export function TemplateField({ isFilled, onFill }: { isFilled: boolean; onFill: (template: WorkOrderTemplateItem) => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [chosen, setChosen] = useState<Choice | null>(null);
  const [asked, setAsked] = useState<Choice | null>(null);
  const find = useCallback(async (search: string): Promise<Choice[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-order-templates', { params: { path: { orgId }, query } }));
    return items.map((template) => ({ id: template.id, label: template.name, template }));
  }, [orgId]);
  const fill = (choice: Choice) => {
    setChosen(choice);
    onFill(choice.template);
  };
  const choose = (choice: Choice | null) => {
    if (choice && isFilled) {
      setAsked(choice);
    } else if (choice) {
      fill(choice);
    } else {
      setChosen(null);
    }
  };
  return (
    <>
      <RecordPicker
        label={t('templates.template')}
        placeholder={t('templates.find')}
        none={t('templates.none')}
        find={find}
        value={chosen}
        onChange={choose}
        status={undefined}
      />
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('templates.replaceTitle')}
        description={t('templates.replaceQuestion')}
        actionLabel={t('templates.replace')}
        cancelLabel={t('common.cancel')}
        onAction={() => {
          if (asked) {
            fill(asked);
            setAsked(null);
          }
        }}
      />
    </>
  );
}
