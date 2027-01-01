import type { ReactNode } from 'react';
import type { Form } from '../../shell/useForm';
import { VendorDialog } from '../vendors/VendorDialog';
import { useRefreshPurchases } from './purchasing';

/** A dialog that sends one change of the purchases. */
export function PurchaseDialog(props: {
  title: string; subtitle?: string | undefined; saveLabel?: string; isDestructive?: boolean;
  form: Pick<Form<string>, 'error' | 'isUnsaved' | 'isPending' | 'formProps'>;
  onClose: () => void; children: ReactNode;
}) {
  return <VendorDialog {...props} refresh={useRefreshPurchases()} />;
}
