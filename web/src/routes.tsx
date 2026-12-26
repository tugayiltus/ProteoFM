import type { RouteObject } from 'react-router';
import { movedPages, movedTrialPages, type OldAddress } from './oldAddresses';
import { BrokenPage, NotFoundPage } from './shell/ErrorPages';
import { MovedPage } from './shell/MovedPage';
import { SignedIn } from './shell/SignedIn';

const page = (load: () => Promise<{ default: React.ComponentType }>) => async () => ({ Component: (await load()).default });

const moved = (addresses: readonly OldAddress[]): RouteObject[] =>
  addresses.map(({ from, to }) => ({ path: from, element: <MovedPage to={to} /> }));

/** Pages to try components with. The production build leaves them out. `npm run e2e` builds with the mode `trial`. */
const trialRoutes: RouteObject[] = import.meta.env.DEV || import.meta.env.MODE === 'trial'
  ? [
    { path: '/trial/form', lazy: page(() => import('./trial/FormPage')) },
    { path: '/trial/table', lazy: page(() => import('./trial/TablePage')) },
    ...moved(movedTrialPages),
  ]
  : [];

export const routes: RouteObject[] = [
  {
    ErrorBoundary: BrokenPage,
    HydrateFallback: () => null,
    children: [
      { path: '/sign-in', lazy: page(() => import('./features/auth/SignInPage')) },
      { path: '/forgot-password', lazy: page(() => import('./features/auth/ForgotPasswordPage')) },
      { path: '/reset-password', lazy: page(() => import('./features/auth/ResetPasswordPage')) },
      { path: '/verify-email', lazy: page(() => import('./features/auth/VerifyEmailPage')) },
      { path: '/invitations', lazy: page(() => import('./features/invitations/OpenInvitationPage')) },
      { path: '/invitations/accept', lazy: page(() => import('./features/invitations/AcceptInvitationPage')) },
      { path: '/invitations/phone', lazy: page(() => import('./features/invitations/PhoneInvitationPage')) },
      { path: '/register', lazy: page(() => import('./features/onboarding/RegisterPage')) },
      { path: '/register/confirm', lazy: page(() => import('./features/onboarding/ConfirmRegistrationPage')) },
      { path: '/organizations/new', lazy: page(() => import('./features/onboarding/NewOrganizationPage')) },
      { path: '/join', lazy: page(() => import('./features/joining/JoinPage')) },
      { path: '/join/request', lazy: page(() => import('./features/joining/JoinRequestPage')) },
      ...moved(movedPages),
      {
        element: <SignedIn />,
        children: [
          { path: '/', lazy: page(() => import('./features/home/HomePage')) },
          { path: '/dashboard', lazy: page(() => import('./features/dashboard/DashboardPage')) },
          { path: '/reports/work-orders', lazy: page(() => import('./features/reports/ReportPage')) },
          { path: '/activity', lazy: page(() => import('./features/activity/ActivityPage')) },
          { path: '/menu', lazy: page(() => import('./features/home/MenuPage')) },
          { path: '/organizations/select', lazy: page(() => import('./features/auth/OrganizationsPage')) },
          { path: '/locations', lazy: page(() => import('./features/locations/LocationsPage')) },
          { path: '/locations/:id', lazy: page(() => import('./features/locations/LocationPage')) },
          { path: '/locations/:id/label', lazy: page(() => import('./features/labels/LocationLabelPage')) },
          { path: '/assets', lazy: page(() => import('./features/assets/AssetsPage')) },
          { path: '/assets/critical', lazy: page(() => import('./features/assets/CriticalAssetsPage')) },
          { path: '/assets/new', lazy: page(() => import('./features/assets/NewAssetPage')) },
          { path: '/assets/:id', lazy: page(() => import('./features/assets/AssetPage')) },
          { path: '/assets/:id/edit', lazy: page(() => import('./features/assets/EditAssetPage')) },
          { path: '/assets/:id/label', lazy: page(() => import('./features/labels/LabelPage')) },
          { path: '/scan', lazy: page(() => import('./features/labels/ScanPage')) },
          { path: '/q/:code', lazy: page(() => import('./features/labels/ResolvePage')) },
          { path: '/portal/requests', lazy: page(() => import('./features/requests/MyRequestsPage')) },
          { path: '/portal/requests/new', lazy: page(() => import('./features/requests/NewRequestPage')) },
          { path: '/portal/requests/:id', lazy: page(() => import('./features/requests/RequestPage')) },
          { path: '/operations/approvals', lazy: page(() => import('./features/requests/ApprovalsPage')) },
          { path: '/work-orders', lazy: page(() => import('./features/workOrders/WorkOrdersPage')) },
          { path: '/work-orders/new', lazy: page(() => import('./features/workOrders/NewWorkOrderPage')) },
          { path: '/work-orders/:id', lazy: page(() => import('./features/workOrders/WorkOrderPage')) },
          { path: '/work-orders/:id/edit', lazy: page(() => import('./features/workOrders/EditWorkOrderPage')) },
          { path: '/maintenance/plans', lazy: page(() => import('./features/maintenance/PlansPage')) },
          { path: '/maintenance/plans/new', lazy: page(() => import('./features/maintenance/NewPlanPage')) },
          { path: '/maintenance/plans/:id', lazy: page(() => import('./features/maintenance/PlanPage')) },
          { path: '/maintenance/plans/:id/edit', lazy: page(() => import('./features/maintenance/EditPlanPage')) },
          { path: '/maintenance/plans/:id/periods/:day', lazy: page(() => import('./features/maintenance/PeriodPage')) },
          { path: '/maintenance/calendar', lazy: page(() => import('./features/maintenance/CalendarPage')) },
          { path: '/notifications', lazy: page(() => import('./features/notifications/NotificationsPage')) },
          { path: '/profile/notifications', lazy: page(() => import('./features/notifications/PreferencesPage')) },
          { path: '/field/my-jobs', lazy: page(() => import('./features/field/MyJobsPage')) },
          { path: '/field/my-jobs/:id', lazy: page(() => import('./features/field/MyJobPage')) },
          { path: '/profile', lazy: page(() => import('./features/profile/ProfilePage')) },
          { path: '/admin/organization', lazy: page(() => import('./features/organization/OrganizationPage')) },
          { path: '/admin/authentication', lazy: page(() => import('./features/admin/AuthenticationPage')) },
          { path: '/admin/members', lazy: page(() => import('./features/members/MembersPage')) },
          { path: '/admin/roles', lazy: page(() => import('./features/members/RolesPage')) },
          { path: '/admin/invitations', lazy: page(() => import('./features/invitations/InvitationsPage')) },
          { path: '/admin/imports', lazy: page(() => import('./features/imports/ImportsPage')) },
          { path: '/admin/join-requests', lazy: page(() => import('./features/joining/JoinRequestsPage')) },
          { path: '/admin/personal-data', lazy: page(() => import('./features/personalData/DataRequestsPage')) },
          { path: '/admin/departments', lazy: page(() => import('./features/departments/DepartmentsPage')) },
          { path: '/admin/categories', lazy: page(() => import('./features/categories/CategoriesPage')) },
          { path: '/admin/request-catalog', lazy: page(() => import('./features/requestCatalog/RequestCatalogPage')) },
          { path: '/admin/request-catalog/:id', lazy: page(() => import('./features/requestCatalog/ServicePage')) },
          { path: '/admin/request-catalog/:id/draft', lazy: page(() => import('./features/requestCatalog/DraftPage')) },
          { path: '/admin/request-catalog/:id/preview', lazy: page(() => import('./features/requestCatalog/PreviewPage')) },
          { path: '/admin/request-categories', lazy: page(() => import('./features/workCatalog/RequestCategoriesPage')) },
          { path: '/admin/request-routing', lazy: page(() => import('./features/requestRouting/RoutingPage')) },
          { path: '/admin/request-routing/preview', lazy: page(() => import('./features/requestRouting/RoutingPreviewPage')) },
          { path: '/admin/request-routing/versions/:number', lazy: page(() => import('./features/requestRouting/RoutingVersionPage')) },
          { path: '/admin/calendars', lazy: page(() => import('./features/calendars/CalendarsPage')) },
          { path: '/admin/sla', lazy: page(() => import('./features/sla/PoliciesPage')) },
          { path: '/admin/escalations', lazy: page(() => import('./features/sla/EscalationsPage')) },
          { path: '/admin/closure-codes', lazy: page(() => import('./features/workCatalog/ClosureCodesPage')) },
          { path: '/procedures', lazy: page(() => import('./features/procedures/ProceduresPage')) },
          { path: '/procedures/:id', lazy: page(() => import('./features/procedures/ProcedurePage')) },
          { path: '/procedures/:id/edit', lazy: page(() => import('./features/procedures/EditorPage')) },
          { path: '/procedures/:id/preview', lazy: page(() => import('./features/procedures/PreviewPage')) },
          { path: '/ready-forms', lazy: page(() => import('./features/procedures/ReadyFormsPage')) },
          { path: '/ready-forms/:code', lazy: page(() => import('./features/procedures/ReadyFormPage')) },
          { path: '/forms', lazy: page(() => import('./features/procedures/FormsPage')) },
          { path: '/admin/templates', lazy: page(() => import('./features/workOrders/TemplatesPage')) },
          { path: '/admin/work-types', lazy: page(() => import('./features/workCatalog/WorkTypesPage')) },
          { path: '/admin/teams', lazy: page(() => import('./features/teams/TeamsPage')) },
          { path: '/trial', lazy: page(() => import('./features/trial/TrialPage')) },
          { path: '/profile/data', lazy: page(() => import('./features/personalData/OwnDataPage')) },
          { path: '/profile/security', lazy: page(() => import('./features/profile/SecurityPage')) },
          ...trialRoutes,
          { path: '*', element: <NotFoundPage /> },
        ],
      },
    ],
  },
];
