import type { RoutePath, TrialPath } from './routeManifest';

/** An address of the time before the English ones, and the one that took its place. */
export type OldAddress<To extends string = string> = { from: string; to: To };

/** Old addresses that lead on. The address in a QR code, `/q/:code`, never changed. */
export const movedPages: readonly OldAddress<RoutePath>[] = [
  { from: '/aktiviteler', to: '/activity' },
  { from: '/bildirimler', to: '/notifications' },
  { from: '/bulgular', to: '/findings' },
  { from: '/formlar', to: '/forms' },
  { from: '/is-emirleri/yeni', to: '/work-orders/new' },
  { from: '/is-emirleri', to: '/work-orders' },
  { from: '/kayit', to: '/register' },
  { from: '/kurulus-sec', to: '/organizations/select' },
  { from: '/kurulus/yeni', to: '/organizations/new' },
  { from: '/prosedurler', to: '/procedures' },
  { from: '/lokasyonlar', to: '/locations' },
  { from: '/operasyon/onay', to: '/operations/approvals' },
  { from: '/panel', to: '/dashboard' },
  { from: '/portal/talepler/yeni', to: '/portal/requests/new' },
  { from: '/portal/talepler', to: '/portal/requests' },
  { from: '/profil/bildirimler', to: '/profile/notifications' },
  { from: '/profil', to: '/profile' },
  { from: '/denetimler/:id/sonuc', to: '/inspections/:id' },
  { from: '/denetimler', to: '/inspections' },
  { from: '/raporlar/is-emirleri', to: '/reports/work-orders' },
  { from: '/saha/islerim', to: '/field/my-jobs' },
  { from: '/varliklar/:id/etiket', to: '/assets/:id/label' },
  { from: '/varliklar/yeni', to: '/assets/new' },
  { from: '/varliklar/kritik', to: '/assets/critical' },
  { from: '/varliklar', to: '/assets' },
  { from: '/yonetim/ice-aktarim', to: '/admin/imports' },
  { from: '/yonetim/uyeler', to: '/admin/members' },
  { from: '/yonetim/departmanlar', to: '/admin/departments' },
  { from: '/yonetim/ekipler', to: '/admin/teams' },
  { from: '/yonetim/kategoriler', to: '/admin/categories' },
  { from: '/yonetim/kurulus', to: '/admin/organization' },
  { from: '/yonetim/sablonlar', to: '/admin/templates' },
  { from: '/yonetim/sla', to: '/admin/sla' },
  { from: '/yonetim/talep-katalogu', to: '/admin/request-catalog' },
  { from: '/davet/kabul', to: '/invitations/accept' },
  { from: '/davet', to: '/invitations' },
  { from: '/giris', to: '/sign-in' },
  { from: '/katil/istek', to: '/join/request' },
  { from: '/katil', to: '/join' },
  { from: '/tara', to: '/scan' },
  { from: '/bakim/planlar', to: '/maintenance/plans' },
  { from: '/bakim/takvim', to: '/maintenance/calendar' },
  { from: '/bulgular', to: '/findings' },
  { from: '/deneme', to: '/trial' },
  // The pages of single records, for bookmarks and links in old mails.
  { from: '/is-emirleri/:id', to: '/work-orders/:id' },
  { from: '/lokasyonlar/:id', to: '/locations/:id' },
  { from: '/portal/talepler/:id', to: '/portal/requests/:id' },
  { from: '/saha/islerim/:id', to: '/field/my-jobs/:id' },
  { from: '/varliklar/:id', to: '/assets/:id' },
];

/** Leads on in the trial build only, because the production build does not hold the page. */
export const movedTrialPages: readonly OldAddress<TrialPath>[] = [
  { from: '/deneme/tablo', to: '/trial/table' },
];

/**
 * Old addresses of pages that do not exist yet. They show the page for an unknown address. As soon as one of the new
 * addresses gets a page, `routes.test.tsx` demands that its line moves up into `movedPages`.
 */
export const plannedPages: readonly OldAddress[] = [
  { from: '/butceler', to: '/budgets' },
  { from: '/depolar', to: '/warehouses' },
  { from: '/entegrasyonlar', to: '/integrations' },
  { from: '/guvenilirlik', to: '/reliability' },
  { from: '/is-gucu', to: '/workforce' },
  { from: '/is-plani', to: '/work-schedule' },
  { from: '/kontroller', to: '/checks' },
  { from: '/maliyetler', to: '/costs' },
  { from: '/mesajlar', to: '/messages' },
  { from: '/olcumler', to: '/measurements' },
  { from: '/panolar', to: '/dashboards' },
  { from: '/parcalar', to: '/parts' },
  { from: '/raporlar/operasyon', to: '/reports/operations' },
  { from: '/raporlar', to: '/reports' },
  { from: '/saha-servis', to: '/field-service' },
  { from: '/satinalma/karsilastir', to: '/purchasing/comparison' },
  { from: '/satinalma', to: '/purchasing' },
  { from: '/sayaclar', to: '/meters' },
  { from: '/tedarikci/isler', to: '/vendor/jobs' },
  { from: '/tedarikciler', to: '/vendors' },
  { from: '/varliklar/:id/durus', to: '/assets/:id/downtime' },
  { from: '/yonetim/akislar', to: '/admin/workflows' },
  { from: '/yonetim/yetkiler', to: '/admin/permissions' },
];

/** The address that took the place of an old one. Every other address comes back unchanged. */
export const currentPath = (path: string): string => movedPages.find(({ from }) => from === path)?.to ?? path;
