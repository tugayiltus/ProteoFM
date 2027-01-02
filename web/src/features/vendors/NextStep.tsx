import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { editVendorAddress, useVendorContracts, useVendorDocuments, type VendorDetails } from './vendors';

/** What keeps a vendor from its next job, the most urgent first. A vendor that lacks nothing has no notice. */
export function NextStep({ vendor, onOpen }: { vendor: VendorDetails; onOpen: (tab: 'contracts' | 'documents') => void }) {
  const { t } = useTranslation();
  const contracts = useVendorContracts(vendor.id);
  const documents = useVendorDocuments(vendor.id);
  const error = contracts.error ?? documents.error;
  if (!contracts.data || !documents.data) {
    return <ProblemBanner error={error} />;
  }

  if (!contracts.data.some(({ isOpen }) => isOpen)) {
    return (
      <Banner
        status="warning"
        title={t('vendors.noContract')}
        endContent={<Button label={t('vendors.tabs.contracts')} onClick={() => onOpen('contracts')} />}
      />
    );
  }

  if (documents.data.some(({ isExpired }) => isExpired)) {
    return (
      <Banner
        status="warning"
        title={t('vendors.expiredPaper')}
        endContent={<Button label={t('vendors.tabs.documents')} onClick={() => onOpen('documents')} />}
      />
    );
  }

  return !vendor.contactEmail && !vendor.contactPhone && (
    <Banner
      status="info"
      title={t('vendors.noContact')}
      endContent={<Button label={t('departments.edit')} href={editVendorAddress(vendor.id)} />}
    />
  );
}
