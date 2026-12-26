import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useProcedure } from '../procedures/procedures';

/** Says that the procedure of a published plan is archived. Its work goes on, so nobody has to do anything at once. */
export function ArchivedProcedure({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useProcedure(id);
  return (
    <>
      <ProblemBanner error={error} />
      {data?.isActive === false && <Text color="secondary">{t('maintenance.procedureArchived')}</Text>}
    </>
  );
}
