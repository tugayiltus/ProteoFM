import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Selector } from '@astryxdesign/core/Selector';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import type { LocationItem } from '../locations/locations';

interface Props {
  input: ReturnType<Form<string>['field']>;
  sites: LocationItem[];
  /** Whether the form holds something that belongs to the present site and goes away with it. */
  hasEntries: boolean;
  onChange: (site: string) => void;
}

/** The site of a program or a route. Places, teams and people belong to it, so another site takes them away. That asks first. */
export function SiteSelector({ input, sites, hasEntries, onChange }: Props) {
  const { t } = useTranslation();
  const [asked, setAsked] = useState<string | null>(null);
  return (
    <>
      <Selector
        {...input}
        label={t('members.site')}
        placeholder={t('common.choose')}
        options={sites.map(({ id, name }) => ({ value: id, label: name }))}
        onChange={(next) => (hasEntries && next !== input.value ? setAsked(next) : onChange(next))}
        hasSearch
      />
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('inspectionPrograms.changeSite')}
        description={t('inspectionPrograms.changeSiteQuestion')}
        actionLabel={t('inspectionPrograms.changeSite')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        onAction={() => {
          if (asked !== null) {
            onChange(asked);
          }

          setAsked(null);
        }}
      />
    </>
  );
}
