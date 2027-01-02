# Screens

One section for each screen that exists. Later cards add theirs. Test ids name a test file and, after the colon, the
part that proves the point. For every screen `screens.spec.ts` checks accessibility in light and dark, no sideways
scrolling at 320 px and at 200% text, in Chromium and WebKit.

## Common rules

- Platform: web, from 320 px. Below the width of the side navigation the menu is the page `/menu`.
- Waiting, empty, error and refused states have a text, not only a color. Errors come from `docs/reference/errors.md`.
- A form names every wrong field and moves the focus to the first one. A saved change is announced to screen readers.
- After a move inside the app the focus is on the heading of the new page.
- Paths below stand under `/api/v1`. Screens for signed-in people send others to `/sign-in?next=…` and back.
- Filters, sorting and the page of a list stand in the address where a list has them, so a link and the way back show the
  same rows. The section of a screen names its filters.
- Every page has a choice of the language: at the head of the side navigation, or below the form before the sign-in. The
  order is the open choice, the saved choice, the browser, the organization, Turkish (ADR-0032). A change keeps the
  address and what is typed. For signed-in people it is saved with `PUT /profile/language`; if that fails, the choice stays
  in this tab and the reason stands below it. **Tests:** `language.test.tsx`, `LanguageTests`.

## `/sign-in` Sign in

- **Actor:** everybody. **API:** `POST /auth/providers/discover`, `POST /auth/local/sign-in`,
  `POST /auth/ldap/{providerId}/sign-in`, `GET /auth/oidc/{providerId}/challenge`.
- **Tests:** `signIn.test.tsx`, `flows.spec.ts`, `LocalSignInTests`, `LdapSignInTests`, `OidcSignInTests`.

| Field | Type | Required | Default | Validation | Shown when |
| --- | --- | --- | --- | --- | --- |
| Language | Choice of five | Yes | The last choice on this device, then the browser, then Turkish | One of the list | Always |
| Organization | Text | Yes | Empty | – | First step |
| Email address | Email | Yes | Empty | – | First step |
| User name | Text | Yes | Empty | – | A directory was chosen |
| Password | Password | Yes | Empty | – | Second step |
| Code, or recovery code | Text | Yes | Empty | – | The server asks for the second factor |

Actions: find the ways of sign-in, sign in, open a provider, choose another way, go back. Side effects: a new session
and the audit event `session.started`; an unknown identity of a provider stores a request for the administrator. The
answer never says whether the account, the password or the organization was wrong.

## `/forgot-password` Reset your password

- **Actor:** everybody. **API:** `POST /auth/password/forgot`. **Tests:** `mailPages.test.tsx`, `AccountMailTests`.
- **Fields:** organization and email address, both required.
- Side effect: a mail, at most one every five minutes. The page shows the same text for an unknown address.

## `/reset-password` Choose a new password

- **Actor:** the owner of the link, valid for one hour. **API:** `POST /auth/password/reset`.
  **Tests:** `mailPages.test.tsx`, `AccountMailTests`, `journey.spec.ts`.
- **Fields:** new password (required, at least 12 characters, not a simple one).
- Side effects: all sessions of the account end. A link without its parts leads to `/forgot-password`.

## `/verify-email` Confirm your email address

- **Actor:** the owner of the link. **API:** `POST /auth/email/confirm`, `POST /auth/email/request-confirmation`.
  **Tests:** `mailPages.test.tsx`, `AccountMailTests`.
- **Fields:** none for the confirmation, which needs a click so that a mail scanner does not do it. Organization and
  email address for a new link.

## `/` Overview and `/menu` Menu

- **Actor:** every member. **API:** `GET /me`. **Tests:** `shell.test.tsx`.
- Links to the pages the person may open. The link to the connections appears with `ManageOrgSettings` only.
- **Critical assets:** with `ViewAssets`, up to five critical assets that are down or faulty, and the way to all of them. When all of
  them work, the page says so. **API:** `GET /assets/critical`. **Tests:** `home.test.tsx`.
- **Next steps:** the last part of the page, after an organization was opened: people with `ManageOrgSettings` see locations, people, import and
  labels, each with a link and whether it is done. The server derives that from the records. All administrators share the
  list. Hiding it is no loss: `/admin/organization` brings it back. **API:** `GET` and `PUT settings/setup-tour`.
  **Tests:** `onboarding.test.tsx`, `OnboardingTests`.

## `/organizations/select` Choose an organization

- **Actor:** every member. **API:** `GET /me`, `POST /auth/organization`. **Tests:** `profile.test.tsx`,
  `SessionTests`.
- Action: open an organization. The client drops all data of the former one. An organization with its own rules asks
  for a new sign-in.

## `/profile` Profile

- **Actor:** every member. **API:** `GET /profile`, `PUT /profile`. **Tests:** `profile.test.tsx`, `ProfileTests`,
  `journey.spec.ts`.

| Field | Type | Required | Default | Validation |
| --- | --- | --- | --- | --- |
| Name | Text | Yes | Saved value | 1 to 200 characters |
| Email address | Text, read only | – | Saved value | – |
| Language | Choice of five, or as in the browser and else that of the organization | Yes | Saved value | One of the list |
| Time zone | Choice, or that of the organization | Yes | Saved value | A known time zone |

Side effects: the language changes at once, the audit event `profile.updated` and an outbox event. If somebody else
has saved in the meantime, nothing is overwritten and the page offers the current version.

- **View:** date format and first day of the week, saved at once and by themselves. They change only how this person sees
  dates and weeks, never a due time. **API:** `GET` and `PUT /user-preferences`. **Tests:** `dateText.test.ts`,
  `days.test.ts`, `UserPreferenceTests`.
- **Phone number:** a part of its own below the form, only when the installation sends text messages (ADR-0034). A number
  with its country gets a code of 6 digits. A message on the page says that a code was sent, also for the next one. The code confirms
  the number, and another number needs another code. Change and remove
  are always possible; without text messages only remove. **API:** `GET`, `PUT` and `DELETE /profile/phone`,
  `POST /profile/phone/confirm`. **Tests:** `phone.test.tsx`, `PhoneTests`.

## `/profile/security` Security

- **Actor:** every member. **API:** `GET /profile/security`, `PUT /profile/password`,
  `POST /profile/mfa/{setup,enable,disable,recovery-codes}`, `GET /profile/identities`,
  `POST /profile/identities/{providerId}`, `POST /profile/identities/{providerId}/ldap`,
  `DELETE /profile/identities/{identityId}`.
- **Tests:** `security.test.tsx`, `AccountSecurityTests`.

| Part | Fields | Shown when |
| --- | --- | --- |
| Password | Current password, new password (at least 12 characters), code when the second factor is on | The account has a password here |
| Two-step sign-in | Password, code; a key and an address for the app; recovery codes, shown once | The account has a password here |
| Connected sign-ins | Password and code; user name and password for a directory | Always; connecting needs a provider that is on |

Side effects: a new password ends all other sessions. Removing a connection asks first and ends its sessions.

## `/profile/data` Personal data

- **Who:** every member, only the own requests. **API:** `GET` and `POST /profile/data-requests`, `POST /profile/leave`,
  `POST /profile/close`, `POST /profile/reauthenticate`, `GET /orgs/{orgId}/settings`.
- **Tests:** `personalData.test.tsx`, `personalData.spec.ts`, `screens.spec.ts`, `PersonalDataTests`, `OidcSignInTests`,
  `LdapSignInTests`.

| Part | Fields | What it does |
| --- | --- | --- |
| Confirm who you are | None | Sends the person to the provider again. Shown only after a sign-in at a provider |
| What the organization says | None | The text that the organization has written about keeping data, if there is one |
| Ask about your data | Kind (correction or deletion), details (required for a correction, up to 1,000 characters) | Creates a request. Nothing is changed or deleted |
| Your requests | None | State, reason, and for an approved deletion each field: cleared, pending or kept, with the cause |
| Leave the organization | None | Ends this one membership. The account and other memberships stay |
| Close account | None | Ends every membership, withdraws open requests to join, and makes the account unusable. It deletes no data |

- **Confirmation:** the password, and the second factor if there is one. After a sign-in at a provider, a sign-in there
  that is at most ten minutes old counts instead. Closing an account that has a password always needs that password.
- **History:** a local sign-in sees the requests in every organization, a sign-in at a provider only those in its own.
- **Refused:** a wrong password, a sign-in that is too old, a second open request of the same kind, and leaving or
  closing as the last administrator.
- **Side effects:** leaving and closing end the session. The audit trail and the outbox get an event for each of them.

## `/messages` Messages

- **Purpose:** the conversations of the signed-in person with single persons and with the own departments, the one with the latest message first.
- **Who:** members who may see work orders somewhere. Guests and people who only ask for work do not get the page.
- **Shows:** name, person or department, time of the latest message, unread messages and whether the conversation is muted. The search looks into
  the names only. "New conversation" opens the one conversation with a person or a department; a second time leads to the same one.
- **Navigation:** the entry shows how many messages are unread, in all conversations together. A muted conversation counts too.
- **Live:** one connection for the whole app (`usePresenceSync.ts`) names numbers only. The texts are read with the rights of the reader. When it is
  away for more than five seconds a notice says so, and what was missed is read as soon as it is back.
- **API:** `GET /conversations`, `POST /conversations`, `GET /conversations/people`, `GET /conversations/departments`, `GET /messages/live`.
- **Tests:** `messages.test.tsx`, `live.test.tsx`, `messages.spec.ts` (against the real server), `screens.spec.ts`, `MessageTests`, `MessageLiveTests`.

## `/messages/:id` One conversation

- **Thread:** the latest messages first on the screen, older ones by a button. A line marks where the new ones began when the page was opened.
  Only what others write while the page is open is read out, politely.
- **Sending:** a message stands as "Sending", "Sent" or "Not sent". "Try again" uses the same key, so nothing arrives twice. A refused message can go
  back into the field. What is written stays when the person looks at another page, until the browser window is closed or loaded again.
- **More in a message:** up to 10 files with the state of the virus check, a sound recording that can be heard and thrown away before it is added, up
  to 20 mentioned people of the conversation, and one work order. A reader who may not see the work order learns only that there is one.
  The microphone is asked for when the person begins a recording, never before.
- **People:** connected or last seen, and on duty or off duty, are two separate facts. They are read again every 30 seconds while somebody uses the page.
- **Read marks:** the page tells the server how far the person has read, only while the window is visible. Nobody sees the mark of another person.
- **End:** when the person leaves the organization, the department or loses the right, everything of the conversation goes from the screen and from the memory.
  A sentence says so, and the heading gets the focus.
- **API:** `GET /conversations/{id}`, `/people` and `/messages` below it, `POST /conversations/{id}/messages`, `PUT /conversations/{id}/read`,
  `PUT /conversations/{id}/mute`, `POST /messages/files`, `GET /files/{id}/content`, `DELETE /files/{id}`.
- **Tests:** `messages.test.tsx`, `live.test.tsx`, `messages.spec.ts` (against the real server), `screens.spec.ts`, `MessageTests`, `MessageFileTests`.

## `/notifications` Notifications

- **Who:** every member, only their own.
- **Shows:** what happened, who did it, the work and the time, the newest first. The filter for unread ones stands in the
  address.
- **Name:** a decision about a request does not say who decided, as in the portal.
- **Link:** a decision about a request leads to the portal, everything else to the work order. Opening it marks the
  notification as read. Without the right to see the work, link, number and subject are missing.
- **Marking:** one notification or all of them.
- **API:** `GET /notifications`, `POST /notifications/{id}/read`, `POST /notifications/read-all`.
- **Tests:** `notifications.test.tsx`, `screens.spec.ts`, `NotificationTests`.

## `/profile/location-sharing` Share my position

- **Who:** every member, only for themselves and the current organization.
- **Before the start:** purpose, who can look, time between two positions and time to keep them stand above the button. The
  browser is asked for its permission only after the person has pressed it. A refusal is explained and starts nothing.
- **While it runs:** pause, resume, stop, and a new consent after a new decision. A notice stands above every page of the app
  while this browser sends. After a new start of the app nothing is sent until the person says so again.
- **Other sign-ins:** only the one that started can send. Every other one can stop (ADR-0074).
- **History:** the own sessions with the reason of the end, the positions that are still kept with time, accuracy and the end of
  the keeping, and who looked. There is no map and no link to one, because a position never leaves the installation.
- **API:** `GET` of `/profile/location-sharing` and of `/sessions`, `/sessions/{id}/points` and `/looks` below it, `POST` of `/start`, `/pause`, `/resume`, `/consent` and `/stop` below it.
- **Tests:** `locationSharing.test.tsx`, `sender.test.tsx`, `history.test.tsx`, `screens.spec.ts`, `problems.test.tsx`.

## `/profile/notifications` Notification settings

- **Who:** every member, only for themselves and the current organization.
- **Switches:** comments, mentions, delays and reminders, status changes, and email. They count separately, and each one is
  saved at once. Email needs the kind of event to be turned on too.
- **Messages:** all, direct ones and mentions, only mentions, or none make a notification, and one switch says whether they also go out by email.
  Only members who can use the messages see this part. Without email the notification still stands in the app.
- **Refused:** a switch that was not saved goes back, and the page says why.
- **API:** `GET` and `PUT` of `/notification-preferences`, `/notification-preferences/mail` and `/messages/preference`.
- **Tests:** `notifications.test.tsx`, `screens.spec.ts`, `NotificationTests`, `MessageNotificationTests`.

## `/admin/authentication` Sign-in connections

- **Actor:** `ManageOrgSettings`; others get "not allowed". **API:** all paths under
  `/orgs/{orgId}/auth-providers` and `/orgs/{orgId}/link-requests`.
- **Tests:** `authentication.test.tsx`, `ProviderAdministrationTests`.
- `?connection={id}` opens one connection, `?connection=new` a new one.

| Field | Type | Required | Default | Validation | Shown for |
| --- | --- | --- | --- | --- | --- |
| Type | OpenID Connect or directory | Yes | – | Fixed after creation | Both |
| Name | Text | Yes | Empty | 1 to 200 characters | Both |
| Longest session in minutes | Whole number | No | Limit of the organization | 5 to 600 | Both |
| Issuer address | HTTPS address | Yes | Empty | Up to 400 characters, approved by the operator | OpenID Connect |
| Client ID | Text | Yes | Empty | Up to 200 characters | OpenID Connect |
| Client secret | Password | After a change of the address | Empty; never shown | – | OpenID Connect |
| Servers | Lines `host:port` | Yes | Empty | 1 to 5, approved by the operator | Directory |
| Encryption | LDAPS or StartTLS | Yes | LDAPS | – | Directory |
| Account for searches, search below | DN | Yes | Empty | Up to 500 characters | Directory |
| Password of that account | Password | After a change of the address | Empty; never shown | – | Directory |
| Attribute with the user name | Text | Yes | `uid` | – | Directory |
| Attribute with the permanent ID | `entryUUID` or `objectGUID` | Yes | `entryUUID` | – | Directory |

Actions: create, save, test, turn on (only after a passed test of the current settings), turn off, end all sessions,
add, prefer and remove a mail domain, disconnect a member, connect or refuse a waiting person. Turning off, ending
sessions, removing and disconnecting ask first. Each action writes an audit event, which the history of the
connection shows.

## `/locations` Locations

- **For:** everyone who may see locations in at least one site. The navigation shows the entry only to them.
- **Shows:** a table whose rows open and close: site, building, floor, area, with code and kind. The sites are open at
  the start. An inactive location carries a badge.
- **Search:** by name or code. A hit keeps the locations above it. The search stands in the address (`?search=`), so it
  can be shared, and the focus stays in the field.
- **Actions:** **Add a site** needs the right to manage locations in the whole organization.
- **Narrow screen:** the names stay readable, the kind is reached by scrolling the table.
- **Tests:** `locations.test.tsx`, `locations.spec.ts`, `screens.spec.ts`.

## `/locations/:id` One location, with `new` as the id a new location

- **Shows:** the open section stands in the address (`?tab=`): the details, the locations directly below, the assets, the
  measurements, the open and the past work, the files and the history of the location itself. Assets and work count everything below the
  location too, and never a neighbor. The work is only what the person may open.
- **Who:** `ViewLocations` in the site. The sections with assets and measurements need `ViewAssets`, and a
  site has no measurements of its own. Changing the details and adding or
  deleting files need `ManageLocations`.
- **Details:** the facts stand first. "Edit" opens the inputs, and "Cancel" closes them. It asks first when something was typed.
- **New work:** a request with `CreateRequests` and a work order with `ManageWorkOrders`, both with this place filled in.
- **Inactive:** the page says so and keeps every section, because the history stays. It offers no new request or work order.
- **Not there yet:** maintenance plans (card M1), approved instructions and the binding of procedures to a location (after
  M1 and M2). The page shows no empty place for them.
- **New:** without `parent` a site with a time zone. With `?parent=<id>` a location below it. Only kinds that fit are
  offered.
- **Change:** name, code, time zone of a site, and the place inside the same site. Only active places that can hold the
  location are offered, never the location itself or something below it.
- **Copy:** **Copy this location** opens a dialog with a name, a new code and the place, and says how many locations below
  are copied too. They keep their names, get new codes, and stay inactive when they are inactive. The place can be any active
  one that holds this kind, in every site that the person manages. A whole site has no place, and is copied only with rights in
  the whole organization. Labels, assets, files, work and history are not copied. A refusal stands beside its field. After a lost
  answer the second try makes no second copy. The copy opens, with the focus on its title. **API:** `POST /locations/{id}/copy`.
- **State:** **Deactivate** first tells how many active locations below become inactive too, and how many assets
  there stay in use. **Activate** changes only this location and needs an active one above. A whole site is switched only with rights in the whole organization.
- **Unsaved text:** leaving the page or the section asks first. A new state keeps the text. When another person changed
  the location meanwhile, saving is refused instead of overwriting.
- **Without the right to change:** the values stand as text.
- **Center:** with `ManageLocations` a site has a center, typed or taken from the device. The device is asked for its place only
  at the press of the button. Field rules about the place measure from here.
- **Tests:** `fieldRules.test.tsx`, `locations.test.tsx`, `locations.spec.ts`, `screens.spec.ts`.

## `/admin/members` and `/admin/roles`

- **Who:** members with `ViewMembers`, roles with `AssignRoles`. A site administrator sees only the people with a role in
  the own sites, and only those roles.
- **List:** search by name or email address, filters for role, site and access, 25 people on each page. Filters and page
  stand in the address, so the view can be shared. On a phone the table scrolls inside its own frame.
- **Row:** everything that can be done with a person stands in one menu of the row.
- **Close access:** asks first, ends the sessions of the person in this organization at once and keeps the history.
  **Open access** works without a question. Both need `ManageMembers`.
- **Change roles:** one dialog with all roles of a person, saved in one step. Only sites that the person at the screen
  manages are offered. The organization administrator is offered only with rights in the whole organization.
- **Own roles:** a second dialog gives the roles that the organization made itself, for the whole organization or for sites. They
  stand beside the roles of the app. **API:** `GET` and `PUT /members/{id}/role-profiles` (ADR-0065). The server refuses a role
  with a permission that the person at the screen does not have in that place. **Tests:** `ownRoles.test.tsx`,
  `workflows.spec.ts`, `RoleProfileTests`.
- **Unsaved choice:** Escape does not close the dialog, and leaving the page asks first. When another person changed the
  roles meanwhile, saving is refused and the list can be read again.
- **Hand over administration:** asks first and gives another active member the role for the whole organization, with an
  audit entry and a message to that person. It needs `AssignRoles` for the whole organization. The own role stays, so
  the last administrator can go afterwards. **Tests:** `members.test.tsx`, `HandoverTests`.
- **Refused:** removing the last organization administrator or the last emergency administrator.
- **Tests:** `members.test.tsx`, `members.spec.ts`, `screens.spec.ts`.

## `/admin/permissions` Limits by work type

- **Who:** `ManageMembers` for the whole organization. **API:** `GET /work-type-grants`, `PUT /work-type-grants/{id}` (ADR-0054).
- **List:** the active members with the kinds of work that each of them sees. Search, work type and "with a limit" stand in
  the address. Somebody without a limit sees all types.
- **Change a limit:** one dialog with all kinds of work. A kind that is out of use stays only with whoever has it already.
  When another person changed the limit meanwhile, saving is refused.
- **Own limit:** it is shown without the button to change it. Another administrator changes it, also on the server.
- **What it narrows:** list, search, counters, files, PDF and export together. It never adds a right.
- **Tests:** `workTypeLimits.test.tsx`, `members.spec.ts`, `screens.spec.ts`, `WorkTypeGrantTests`.

## `/admin/workflows` Rules, roles and states

- **Who:** `ManageOrgSettings` for the whole organization. Own roles need `AssignRoles` too. The part of the page stands in the
  address as `tab` (ADR-0065).
- **Rules:** name, trigger, action, and whether a version is in force. **API:** `GET` and `POST /automation-rules`. A form
  writes the draft: when, for which work, and one action. Assign, notify and follow-up work are the only actions. After a rule
  is added, its own page opens.
- **Own roles:** a name and a part of the permissions. **API:** `GET` and `POST /role-profiles`, `PUT /role-profiles/{id}`. Only
  the permissions that the person has in the whole organization are offered. A permission that the role has already stays
  visible, and the server refuses a change of a role that gives more than the person has. A role out of use gives nothing.
- **Names of states:** every state with its own name in each language. **API:** `PUT /status-names/{status}`. The names come
  with the account, so every page shows them at once. An empty language shows the name of the app. Only the name changes.
- **Tests:** `workflows.test.tsx`, `workflows.spec.ts`, `screens.spec.ts`, `RoleProfileTests`, `StatusNameTests`,
  `AutomationTests`.

## `/admin/workflows/:id` One rule

- **Who:** `ManageOrgSettings` for the whole organization. **API:** `GET` and `PUT /automation-rules/{id}`, `/publish`,
  `/disable`, `/versions`, `/runs`, and `POST /automation-rules/simulate`.
- **Draft:** what the rule would do, in words. Changing it does not touch the version in force.
- **Trial:** compares the draft with the newest 200 pieces of work that the person sees and shows up to 20 that fit, each with
  "would be done" or the reason of the refusal. It writes nothing and tells nobody. The result goes away when the draft changes.
- **Publish and stop:** both ask first. Publishing makes a new version that never changes. A rule that was stopped starts again
  when its draft is published.
- **Versions:** each one can be opened and read as it was, with the time and the person.
- **What the rule did:** every event that fitted, with the version, the work, and the result. A refused action stands there with
  its reason. Work that the person may not see is not named.
- **Tests:** `workflows.test.tsx`, `workflows.spec.ts`, `screens.spec.ts`, `AutomationTests`.

## `/admin/departments` and `/admin/teams`

- **Who:** both lists with `ViewTeams`. Departments belong to the whole organization, so only a person with `ManageTeams`
  in the whole organization changes them and sees their members. Teams belong to a site and are changed with `ManageTeams`
  in that site.
- **Departments:** in the order of the tree, with the names above. Search by name or code, filter for the state.
- **Teams:** search by name, filters for site and state. Both lists show 25 rows on each page, and filters and page stand
  in the address. On a phone the table scrolls inside its own frame.
- **Actions:** one menu in each row. An inactive record can only be activated.
- **Members:** chosen from a search on the server with pages, so every member can be reached. For a team only people who
  may work in its site are offered. All changes are saved in one step.
- **Manager and leader:** titles only, they give no right. The leader is an active member of the team.
- **Deactivate:** asks first. For a department the question tells how many active departments below it are deactivated too.
- **Unsaved choice:** as with the roles. When another person changed the record meanwhile, saving is refused and the list
  can be read again.
- **Refused:** a department below itself, a code or a team name that is in use, links to an inactive department, team or site.
- **Tests:** `departments.test.tsx`, `teams.test.tsx`, `teams.spec.ts`, `screens.spec.ts`.

## `/assets` Assets, `/assets/critical` Critical assets

- **Who:** the navigation shows it with `ViewAssets` in at least one site. The list has only assets of the sites that the
  person can see.
- **Filters:** search, category, site, operating status, criticality and state stand in the address. A value that is
  unknown is left out. The critical list has only assets in use, so it has no filter for criticality and state.
- **Signs:** the operating status has a dot and the criticality a badge. The word always stands beside the color.
- **Actions:** scan a label, open the critical list, and add an asset with `ManageAssets`.
- **Tests:** `assets.test.tsx`, `assets.spec.ts`, `screens.spec.ts`.

## `/assets/:id` One asset

- **At a glance:** the facts also say the health, the next maintenance in the time zone of its plan and, with `ViewWorkOrders` in the site,
  how much work is open, with a link to it. **API:** `GET /assets/{id}/health`, `/maintenance`, `GET /work-orders`.
- **Head:** the less frequent actions stand in "More actions". On a narrow screen everything except the main button stands there.
- **Sections:** technical data, service and warranty, life, parts, maintenance, measurements, files, history. The open one stands in the address.
- **Maintenance:** the last and the next maintenance, and the plans of the asset. People with `ManageWorkOrders` in the site
  start a new plan here, and suspend and resume one.
- **Report a problem:** for an asset in use, with `CreateRequests` in the site. It opens a new request about the asset.
- **Files:** JPEG, PNG, WebP and PDF up to 20 MB. Photos have a preview. A file is always downloaded, never opened as a
  page. A file that was refused stays chosen, so that it can be sent again. Deleting asks first.
- **Manuals:** below the files stand the manuals in force of exactly the brand and model, or the reason why there is none. For an
  asset in use, `ManageWorkOrders` in the site asks here for steps from one of them, and the answer opens on its own page (ADR-0086).
- **Who:** editing, copying, adding a part, the operating status, taking out of use, and adding or deleting a file need
  `ManageAssets` in the site.
- **Refused:** an asset with active parts cannot be taken out of use, and the page tells how many there are. The status of
  an asset out of use cannot change.
- **Center:** with `ManageAssets` an asset has a center for field rules, like a site.
- **Life:** the steps from the purchase to the retirement. People with `ManageAssets` add one, and put an asset that is out of use back.
  An amount needs `ViewStockCosts`, a vendor `ViewVendors`. Below stand the values of the meters and, with `ViewStockCosts`, the spending
  and a plan of the loss of value with the numbers of the person. The plan is marked as a calculation, not accounting, and nothing of
  it is stored. It hides as soon as a number changes. An asset in use is asked for another site here, see `/assets/transfers`.
- **Compliance:** a tab with the controls, the certificates and the measurements of the asset. An asset that is out of use keeps
  them and takes no new ones.
- **Tests:** `manualSteps.test.tsx`, `assetLife.test.tsx`, `costs.spec.ts`, `connections.test.tsx`, `fieldRules.test.tsx`, `assets.test.tsx`, `calendar.test.tsx`, `files.test.tsx`, `assets.spec.ts`, `files.spec.ts`,
  `maintenance.spec.ts`, `screens.spec.ts`.

## `/assets/:id/downtime` Downtime of one asset

- **Who:** everybody with `ViewAssets` in the site reads it. `ViewWorkOrders` in the site records and ends a downtime,
  `ManageAssets` corrects one. A sample asset is read-only.
- **Figures:** standing time, unplanned standing time, failures, mean time between failures, planned maintenance done and age.
  The period stands in the address, and its days are days of the site. A figure without records says that it is unknown,
  never that it is zero. The age counts only from the day of commissioning.
- **Chart:** the times of running and standing in two rows, and the same times as a table.
- **Operating state:** what the asset does now, since when, how that is known and why. It is changed on the page of the asset.
  It changes no downtime and no work, and work on a running asset adds no downtime.
- **Record:** start, end, planned or not, failure mode, reason, effect, root cause and the work on the asset. Without an end
  the downtime is still going on, and an asset has at most one of these.
- **Correct:** needs a reason. The values before stay in the details.
- **Opened by a machine:** the list marks such a downtime. Its details name the machine, the source system and the code instead of a person, and
  say that the end signal of the machine ends the downtime but does not approve the work.
- **Tests:** `reliability.test.tsx`, `stretches.test.ts`, `reliability.spec.ts`, `screens.spec.ts`.

## `/assets/:id/health` Health of one asset

- **Who:** everybody with `ViewAssets` in the site. The check against the past needs `ViewReports` there.
- **Assessment:** Good, Watch it, Poor or Unknown, with the confidence in a word, the last sensor value and the method with its version. With too
  little data no assessment is shown, and the page says that unknown does not mean well.
- **What it rests on:** each comparison with its finding, its reason and the observations beside the usual value. A comparison without enough data
  reads "Not known", never "Nothing stands out". A stretch without values is hatched and called unknown.
- **Check against the past:** false alarms and missed failures first, then the other counts, for a chosen period of at most 366 days. No rate is
  made of them. With too few failures the page says that the counts prove nothing.
- **Way to the pilot runs:** a link to the pilot runs of the asset, only for a person with `ManageWorkOrders` in the site.
- **Tests:** `health.test.tsx`, `pilots.test.tsx`, `screens.spec.ts`.

## `/assets/:id/condition-pilots` Pilot runs of an asset

- **Who:** `ManageWorkOrders` in the site, as for the interval proposals. Anybody else reads why the page is empty, and no request is sent.
- **Each run:** its sensor, its days, whether the data was enough, when it was started and by whom. The page of the list stands in the address.
- **Limits:** the page says that a run is a pilot, forecasts no remaining life and changes no plan and no work.
- **Sample asset:** the page says that its values and failures are made up, and offers no new run.
- **Tests:** `pilots.test.tsx`, `pilots.spec.ts`, `screens.spec.ts`.

## `/assets/:id/condition-pilots/new` New pilot run

- **Who:** as for the list. A sample asset gets the reason instead of the form.
- **Sensor:** only channels of this asset whose values come from a sensor. A counter and readings by hand are left out. A channel that is out of use
  stays, because it has the values from before. Without such a channel the page says so instead of an empty choice.
- **Days:** whole days in UTC, at most 730, and the last one before today. The server checks them, and the refusal stands at the day.
- **Refused:** a run that is there already leads to the list. A channel without sensor values is refused at the field of the sensor.
- **After the start:** the page of the run opens. A second try after a lost answer makes no second run and opens the list.
- **Tests:** `pilots.test.tsx`, `pilots.spec.ts`, `screens.spec.ts`.

## `/assets/:id/condition-pilots/:pilotId` One pilot run

- **Who:** as for the list. Anybody else reads why the page is empty, and no request is sent.
- **First what was looked at:** the days, the sensor, the learning part and the test part, the method with its version, who started the run and
  when. When repairs did not enter because of the rights of that person, the page says so.
- **The signal:** the hours with values in all days and in the test part, the hours without values and the longest gaps. Hours without values are
  called unknown, never normal.
- **Without a result:** a table of what a run needs and what was found. No figure and no chart stands in the place of a result.
- **With a result:** a table with the false alarms, also for 30 days, the missed failures, those that were found, those without values before
  them, the alarms that are not decided yet and the shortest and the median time from an alarm to its failure. The limit alarm of the channel
  has a column of its own that is named a comparison.
- **Limits:** the page says that a run is a pilot, forecasts no remaining life and changes no plan and no work. The interval proposals of the asset
  are the only way to a plan, and a link leads to them.
- **Tests:** `pilots.test.tsx`, `pilots.spec.ts`, `screens.spec.ts`.

## `/assets/:id/production` Production and effectiveness of an asset

- **Who:** `ViewAssets` for the records, `ViewReports` for the effectiveness; without it the page says why the figures are missing. Recording and
  withdrawing need `ManageAssets`, and only an active asset takes new records.
- **Effectiveness:** availability, performance, quality and their product for chosen days. When one part is missing no figure is shown and the part
  is named. A performance above 100 % stays as it is, with a hint to check the ideal rate.
- **Records:** time, planned time, amounts and ideal rate. An unknown amount is called unknown, never zero. A withdrawn record stays with its reason.
- **Tests:** `production.test.tsx`, `intervals.spec.ts`, `screens.spec.ts`.

## `/assets/:id/signals` Signals of one asset

- **Open alarms:** code with its meaning, kind, machine, and since when on the clocks of the site. An alarm that opened a downtime leads to the
  downtimes of the asset and to the work, with the state of the work in words. The newest alarms are shown, and the page says when there are more.
- **Last values:** each channel of the asset with its last value and unit, the quality in words, when it was measured, and whether the
  channel sends. A channel without a value says so, never zero.
- **Submeters:** the use of each submeter of the asset in the last 7 days, until now. The use inside gaps stands apart, a gap is named
  with its length, and a submeter without values says so, never zero. The part is missing when the asset has no submeter.
- **End the alarm:** a dialog that needs a reason. It says that this ends neither the downtime nor the work.
- **ProteoFM only reads:** a sentence says that it never sends a command to a machine.
- **Who:** `ViewAssets` in the site reads it. Ending an alarm needs `ManageWorkOrders` there.
- **API:** `GET /assets/{id}/signals`, `POST /machine-alarms/{id}/end`.
- **Tests:** `signals.test.tsx`, `machines.spec.ts`, `screens.spec.ts`.

## `/locations/:id/label` Label of a location

- **Shows and prints:** the same as the label of an asset. One valid label, and a question before a new one or a revocation.
- **Who:** everyone who sees the location can print. Creating and revoking need `ManageLabels` in the site.
- **Inactive location:** the present label still opens it, and can be printed and revoked. It gets no new one.
- **Tests:** `labels.test.tsx`, `labels.spec.ts`, `screens.spec.ts`.

## `/assets/:id/label` Label of an asset

- **Shows:** the label with its QR code, the code to type and the day it was created. Printing puts only the label on the
  paper, 50 mm wide.
- **Who:** everyone who sees the asset can print. Creating and revoking need `ManageLabels` in the site.
- **One valid label:** a new label revokes the one before. Both this and revoking ask first.
- **Tests:** `labels.test.tsx`, `labels.spec.ts`, `screens.spec.ts`.

## `/scan` Scan a label, `/q/:code` Address of a label

- **Who:** the navigation shows `/scan` with `ViewAssets` or `CreateRequests` in at least one site.
- **Camera:** it starts only with a button. The pictures stay on the device. Without a camera, or without permission, the
  page says so, and the code can always be typed, in any case and with spaces or hyphens.
- **Foreign codes:** only a code of a label is taken from what the camera reads. An address in a QR code is never opened.
- **`/q/:code`:** the QR code of a label holds this address. Who is not signed in signs in first. Then the asset or
  the location opens. The asset has its history and, with `ManageWorkOrders`, the button for new work. People without `ViewAssets` or `ViewLocations` in its site get a new request about it instead.
- **Refused:** a revoked label of an asset is named as such only to people who see the asset. Everyone else, and every revoked
  label of a location, gets the answer for an unknown code. The code is looked up in the organization that is open.
- **Tests:** `labels.test.tsx`, `labels.spec.ts`, `screens.spec.ts`.

## `/assets/transfers` Moves between sites

- **Who:** everybody with `ViewAssets` reads the moves of their sites. The assets page and the life of an asset lead here.
- **Ask:** the life of an asset in use has the button, with `ManageAssets` in its site. The list holds only the sites that the person sees.
- **Accept:** one person of each site with `ManageAssets` there, and two different people. The dialog says first what stays at the old
  site, also how many open work orders. Only the new site gives the place. Nothing moves before the second acceptance.
- **Serial number:** when the new site has the same one, the server refuses, and the dialog asks: keep it, enter another one, or leave
  it empty. Barcodes are unique in the organization, so they cannot clash.
- **End:** each site refuses, and only the old site cancels, both with a reason.
- **Tests:** `transfers.test.tsx`, `costs.spec.ts`, `screens.spec.ts`.

## `/assets/new` New asset, `/assets/:id/edit` Edit an asset

- **Addresses:** `/assets/new?copyOf=<id>` starts as a copy without code and serial number, and `/assets/new?parent=<id>`
  starts at the place of the asset that gets the part.
- **Fields:** the category decides the technical fields. A number is written the way the language writes it. Days are
  calendar days, without a time zone. The site cannot change later.
- **Another category:** the form shows the values that do not fit before it saves. An existing asset keeps them, and they
  are back in the form when the earlier category is chosen again.
- **People:** choosing them needs `ViewMembers`. Others see the present people, and can take off a person who lost the role
  at the site, because the server refuses the card with this person.
- **Unsaved choice:** leaving a changed form asks first. When another person changed the asset meanwhile, saving is refused
  and the current version can be loaded.
- **Tests:** `assets.test.tsx`, `assets.spec.ts`, `screens.spec.ts`.

## `/parts` Parts

- **Who:** the navigation shows it with `ViewStock` in at least one site. Adding a part needs `ManageParts` in the whole
  organization.
- **Views:** a list, cards with the photo, and groups by category, store, bin or supplier. A group leads to the list of its
  parts. View, search and filters stand in the address.
- **Low stock:** a part in use says so as soon as what is free is not above its reorder point. Parts on order count as not here yet.
- **Alike parts:** the SKU stands beside the name everywhere, because two parts can have the same name.
- **Search:** name, SKU, barcode, supplier code, category, supplier and place. "Find by code" reads a code with the camera or
  takes what a scanner types. It only opens the part and never moves stock.
- **Costs:** the column shows only with `ViewStockCosts`.
- **API:** `GET /parts`, `GET /parts/groups`, `GET /parts/lookup`.
- **Tests:** `parts.test.tsx`, `parts.spec.ts`, `screens.spec.ts`, `PartCatalogTests`.

## `/parts/new` New part, `/parts/:id/edit` Change a part

- **Who:** `ManageParts` in the whole organization.
- **Form:** SKU, name, unit, category, barcode, supplier, lead time, levels, unit cost with its currency, and up to 50
  properties. A reorder point needs a maximum, because an order is proposed up to it.
- **Conflict:** when somebody else has saved, the page says so and keeps what was typed.
- **API:** `POST /parts`, `PUT /parts/{id}`.
- **Tests:** `parts.test.tsx`, `screens.spec.ts`, `PartCatalogTests`.

## `/parts/:id` One part

- **Figures:** on hand, reserved, available and the reorder point stand first, with the same sign for low stock.
- **Details:** properties, levels, costs, equivalent parts with the reason, and the assets that take the part.
- **Stock, ledger, files:** the stock in each bin, each movement, and pictures. The server chooses the picture of the cards.
- **Supply:** each store with on hand, reserved and available, the vendors, the last purchase and the last ten movements. With
  a store and a quantity, both in the address, also what is missing there and the ways to get it in the order of the server: a
  transfer before a purchase. A way that is closed says why and has no button. What the person may not see is said in words.
  Each store names who keeps its quantities. The part itself can have another system too, as on the page of a store.
- **Serial numbers:** which work took which numbered piece, when it was handed out and when it came back. A number is found only
  as a whole. Search, place and page stand in the address. Work that the person may not see has no number here.
- **Buttons:** each one shows only with its own right: receive, count, transfer, and take back what was issued.
- **Hand out and take back:** the form reads the QR code of the part with the camera, or takes what a scanner types. A code of
  another part is refused. A part that needs its number asks for one serial number in each line. A return names the numbers
  that are still out. A number that is in use is refused without naming the other work. The same forms open from a work order.
- **API:** `GET /parts/{id}`, `/parts/{id}/supply`, `/parts/{id}/equivalents`, `/parts/{id}/assets`, `/parts/{id}/files`, `GET /stock`,
  `GET /stock/movements`, `GET /stock/serials`.
- **Tests:** `parts.test.tsx`, `supply.test.tsx`, `serials.test.tsx`, `workParts.test.tsx`, `parts.spec.ts`, `materials.spec.ts`,
  `screens.spec.ts`,
  `PartCatalogTests`, `PartPhotoTests`, `ScannedPartTests`.

## `/purchasing` Purchase requests

- **Who:** `RequestPurchases` or `ApprovePurchases` in at least one site. The server sends the own requests and those of the
  own queues; whoever approves sees all of the site.
- **List:** part, quantity, queue, reason and note. State, queue, part, work order and page stand in the address.
- **Ask for a part:** site, part, quantity, category, store, day and note. A request for a work order starts on the page of
  that work order (`Parts to buy`), which also says what is already being bought.
- **Way in:** `?ask=<part>&site=<site>&quantity=<number>`, with `work=<work order>` when it is for work, opens the form with these
  values. The person still sends it. When the part is no longer missing for the work, the page says so and opens no form.
- **Cancel:** the reason is needed and stays with the request. Only an open request can be cancelled.
- **API:** `GET /purchase-requests`, `POST /purchase-requests`, `POST /purchase-requests/{id}/cancel`,
  `GET /work-orders/{id}/purchase-needs`.
- **Tests:** `requests.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseRequestTests`.

## `/purchasing/queues` Purchase queues

- **Who:** the same people read. Adding and changing needs `ApprovePurchases` for the site.
- **Form:** site, name, kind, categories and the people who buy. Only people who may buy at the site can be chosen.
- **API:** `GET /purchase-queues`, `POST /purchase-queues`, `PUT /purchase-queues/{id}`.
- **Tests:** `requests.test.tsx`, `screens.spec.ts`, `PurchaseRequestTests`.

## `/purchasing/comparison` Compare prices

- **Who:** `ManagePurchases` or `ApprovePurchases` for the site.
- **Question:** site, part and quantity. They stand in the address, so that a colleague can open the same comparison.
- **List:** the best price of one unit first, with discount and carriage and without tax. Packs, totals, tax, delivery time and
  the days of the offer stand beside it. The server counts every amount.
- **Not to be ordered:** an offer that has expired or is not valid yet has no rank and says why.
- **Currencies:** there are no exchange rates. Offers in different currencies are not ranked, and the page says so.
- **API:** `GET /purchase-comparisons`.
- **Tests:** `offers.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOfferTests`.

## `/purchasing/offers` Offers of the vendors

- **Who:** `ManagePurchases`.
- **List:** vendor, number, days and prices. Vendor, part, withdrawn offers and page stand in the address.
- **Withdraw:** nobody can order from the offer any more. Orders that were made from it stay as they are.
- **Import:** the link appears with `ImportData`. The result of an imported price list leads back to this page.
- **API:** `GET /supplier-offers`, `POST /supplier-offers/{id}/withdraw`.
- **Tests:** `offers.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOfferTests`.

## `/purchasing/offers/new` Add an offer

- **Who:** `ManagePurchases`.
- **Form:** vendor, number, currency, first and last day, and one or more lines with part, pack, price, discount, tax,
  carriage, delivery time and the code at the vendor. An error of the server stands beside the field of its line.
- **API:** `POST /supplier-offers`.
- **Tests:** `offers.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOfferTests`.

## `/purchasing/orders` Purchase orders

- **Who:** `ManagePurchases` for the orders of the own queues, `ApprovePurchases` for all orders of the site, `ReceiveStock`
  for the orders that were sent. The server leaves out the rest. Prices need the right to see costs.
- **List:** number, state, vendor, store, queue, and the totals with and without tax. State, queue, vendor and page stand in
  the address.
- **API:** `GET /purchase-orders`.
- **Tests:** `orders.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOrderTests`.

## `/purchasing/orders/new` New purchase order

- **Who:** `ManagePurchases`.
- **Start:** a request or an offer of the comparison fills in site, vendor, part, quantity, offer and request.
- **Lines:** each line takes an offer of the vendor that is valid today, or a price that the purchaser enters. A line can take
  over an open request, so that nobody buys it a second time.
- **Totals:** the server counts them when the draft is saved. The page counts nothing.
- **API:** `POST /purchase-orders`, `GET /purchase-comparisons`, `GET /purchase-requests`.
- **Tests:** `orders.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOrderTests`.

## `/purchasing/orders/:id` Purchase order

- **Steps:** submit, approve, reject with a reason, send, make a new version, record an answer of the vendor, cancel or cancel
  the rest with a reason. The server names the steps that the person may take; the page shows no other.
- **Four eyes:** nobody approves the own order. The purchaser reads that somebody else decides.
- **Goods:** a delivery names the bin and the quantity of each line that arrived. More than ordered is refused beside the
  field. A second try after a lost connection sends the same delivery, so it books once. The dialog keeps what was typed.
- **Return and reversal:** a new entry with a reason. Nothing is taken out of the list of deliveries.
- **Versions:** the current one with its totals and lines. Earlier versions stay below with their prices and decisions.
- **API:** `GET /purchase-orders/{id}`, `POST /purchase-orders/{id}/submit`, `/approve`, `/reject`, `/send`, `/revise`,
  `/vendor-answer`, `/cancel`, `/receive`, `POST /purchase-receipts/{id}/return`, `/reverse`.
- **Tests:** `orders.test.tsx`, `receipts.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchaseOrderTests`,
  `PurchaseReceiptTests`.

## `/purchasing/orders/:id/edit` Change purchase order

- **Who:** whoever may change the draft. Another state explains itself instead of a form.
- **Form:** as for a new order. Site, store and vendor stay, because the numbers and the approval belong to them. A person who
  was slower than somebody else reads it and can load the order again.
- **API:** `PUT /purchase-orders/{id}`.
- **Tests:** `orders.test.tsx`, `screens.spec.ts`, `PurchaseOrderTests`.

## `/vendors` Vendors

- **Who:** the navigation shows it with `ViewVendors` in at least one site. Adding a vendor needs `ManageVendors`.
- **List:** name, kind, outside code, the next end of a document and the end of the contract, each with its own warning.
  Search, state and page stand in the address.
- **API:** `GET /vendors`.
- **Tests:** `vendors.test.tsx`, `vendors.spec.ts`, `screens.spec.ts`, `VendorRecordTests`.

## `/vendors/new` New vendor, `/vendors/:id/edit` Change a vendor

- **Who:** `ManageVendors` for the sites of the vendor.
- **Form:** kind, name, outside code, web address, contact, sites, services, and the related parts and assets.
- **Conflict:** when somebody else has saved, the page says so and keeps what was typed.
- **API:** `POST /vendors`, `PUT /vendors/{id}`.
- **Tests:** `vendors.test.tsx`, `screens.spec.ts`, `VendorRecordTests`.

## `/vendors/:id` One vendor

- **Next step:** who may change the vendor sees what keeps it from its next job, the most urgent only: no contract in force, an expired
  document, or no way to reach it. A button leads there.
- **Details:** contact, web address, sites and services covered, related parts and assets, first answer, service level and
  rating. Spending shows only the amounts that the server gives. Without amounts the page says so and shows no zero.
- **Contracts, documents:** targets, the warning before a renewal, and for each document its own warning.
- **Access:** invite a person until a day, send the invitation again, or end the access.
- **Jobs:** the last jobs of the vendor in the sites that the reader may see.
- **API:** `GET /vendors/{id}`, `/overview`, `/contracts`, `/documents`, `/accesses`, `/jobs` below it.
- **Tests:** `vendors.test.tsx`, `screens.spec.ts`, `VendorRecordTests`, `VendorNoticeTests`.

## `/vendor/orders` Orders for a vendor, `/vendor/orders/:id` One of them

- **Who:** a person from outside whose access opens the purchase orders of the vendor (ADR-0067). Without it the list is empty.
- **Shown:** only the version that was sent, with addresses, note, lines and totals. No request, work, approval, queue, other
  offer or person from inside. While the organization changes an order, it is not shown at all.
- **Answers:** accept, decline with a reason, or report a shipment with the expected day. After a partial delivery the next
  shipment can be reported. An answer that the organization wrote down itself does not stand here.
- **Updates:** an open page asks again each minute.
- **API:** `GET /vendor-portal/orders`, `GET /vendor-portal/orders/{id}`, `POST /vendor-portal/orders/{id}/updates`.
- **Tests:** `portalOrders.test.tsx`, `purchasing.spec.ts`, `screens.spec.ts`, `PurchasePortalTests`.

## `/vendor/jobs` Jobs of a vendor, `/vendor/jobs/:id` One of them

- **Who:** a person from outside, whose membership belongs to a vendor (ADR-0063). Every other address leads here, except the
  pages of the own account and the choice between several organizations.
- **Frame:** the name of the organization, the own account and signing out. No menu, search or notice from inside.
- **Steps:** accept, give back with a reason, plan the arrival, report progress, add proof, hand in for review. The page shows
  only the steps that the state allows.
- **Closed:** an ended access, a cancelled job or a contract that is over gives one plain message. Nothing of the job stays on
  the screen. An open page asks again each minute.
- **API:** `GET /vendor-portal/jobs`, `GET /vendor-portal/jobs/{id}`, `POST` on its `/updates` and `/files`.
- **Tests:** `vendorPortal.test.tsx`, `vendors.spec.ts`, `screens.spec.ts`, `VendorPortalTests`, `VendorClosingTests`.

## `/warehouses` Stores

- **Who:** `ViewStock`. Adding a store needs `ManageParts` in its site.
- **Links:** order proposals and slow parts.
- **API:** `GET /warehouses`, `POST /warehouses`.
- **Tests:** `stock.test.tsx`, `screens.spec.ts`, `StockLedgerTests`.

## `/warehouses/:id` One store

- **Stock:** on hand, reserved and available for each part and bin. Receiving, counting and transferring start here.
- **Counting:** the dialog names the quantity of the ledger. A difference needs a reason.
- **Ledger:** every movement with who, when and why. Work that the person may not see is not named. A line is never changed; a
  wrong one gets another line.
- **Reserved for work:** what is held can be handed out. Without `ViewWorkOrders` the number of the work is no link.
- **Bins:** a store or a bin goes out of use only when it is empty.
- **Kept by:** the other system that keeps the stock of the store, and the time of its last list. `ManageParts` adds and removes
  it, `CountStock` books a list with a quantity for each bin. A bin that the list does not name keeps its quantity. A second
  system and a list of a system with another name are refused. After a conflict the entries stay.
- **Quantities:** they change on the screen only after the answer of the server. After a lost answer the same request is sent
  again with the same key, so it counts once.
- **Files:** the stock and the ledger of this store as CSV or Excel.
- **API:** `GET /stock`, `GET /stock/movements`, `GET /stock/reservations`, `POST /stock/receive`, `/count`, `/transfer`,
  `/issue`, `/return`, `GET /stock/export`, `GET /stock/movements/export`, `/warehouses/{id}/bins`, `/stock-sources`,
  `POST /stock-sources/{id}/reconciliations`.
- **Tests:** `stock.test.tsx`, `sources.test.tsx`, `parts.spec.ts`, `screens.spec.ts`, `StockLedgerTests`, `StockReportTests`.

## `/stock/proposals` Order proposals, `/stock/proposals/:id` One proposal

- **Who:** `ViewStock` reads. Only whoever receives goods in that store decides.
- **What it is:** a draft that the server makes when a part falls to its reorder point. The page says that nothing is sent to a
  supplier. There is one open proposal for each part and store.
- **Decision:** accept, or dismiss with a reason. A second person who decides later is told that it is done. Accepting makes a
  purchase request; whoever may see requests gets a link to it.
- **Way in:** the notice about low stock leads to the proposal. It has a switch in `/profile/notifications`.
- **API:** `GET /stock/proposals`, `GET /stock/proposals/{id}`, `POST /stock/proposals/{id}/accept`, `/dismiss`.
- **Tests:** `stock.test.tsx`, `parts.spec.ts`, `notifications.test.tsx`, `screens.spec.ts`, `StockProposalTests`.

## `/stock/slow` Slow parts

- **Shows:** parts that lie in a store and that no work took for the chosen time, with the last issue that the person may see.
- **API:** `GET /stock/slow`.
- **Tests:** `stock.test.tsx`, `screens.spec.ts`, `StockReportTests`.

## `/stock/window-needs` Needs of a window

- **Who:** `ViewStock` for the site. The server counts only work that the person may see.
- **Question:** site, first and last day (at most 92 days together) and asset. They stand in the address. Without days the page
  shows two weeks from today. The days are those of the site.
- **List:** each part with the works that need it, and needed, reserved, used, available, on order, expected delivery, overdue and
  missing in columns of their own. An overdue delivery is marked with a text. No delivery makes the missing quantity smaller.
- **Missing part:** with `RequestPurchases` a link opens the purchase request with part, site and quantity. Nothing is sent by itself.
- **Way in:** the link on `/warehouses`.
- **API:** `GET /stock/window-needs`.
- **Tests:** `windowNeeds.test.tsx`, `materials.spec.ts`, `screens.spec.ts`, `WindowNeedTests`.

## `/quick-parts` Quick parts

- **Who:** `ViewStock`, only the stores of the own sites. The assets that a part fits need `ViewAssetNames`, and the choice of an asset
  needs `ViewAssets`.
- **List:** the short list of each store from the price lists of outside systems: part, number for the order, maker code, variant,
  fitting assets, store, source with the time of its price list, and the stock that the outside system reported with its time. Search,
  store and asset stand in the address. The page names no prices.
- **Stock there:** only information. An old figure says that it is old, and a missing one says that it is not known. Neither is shown as
  reserved or certain.
- **Way to an order:** with `ManagePurchases` a link opens the new order with site and part, with `RequestPurchases` the purchase request.
  Nothing is sent by itself.
- **API:** `GET /quick-parts`.
- **Tests:** `quickParts.test.tsx`, `screens.spec.ts`.

## `/admin/finding-rule` Rule for findings

- **Who:** `ManageOrgSettings` for the whole organization.
- **Choice:** whether corrective work is created never, only for critical findings or for every finding. It counts for
  inspections that are handed in and measurements outside of their limits from now on. A change by somebody else in the meantime is not overwritten.
- **Tests:** `findings.test.tsx`, `screens.spec.ts`, `CorrectiveWorkTests`.

## `/dispatch/live` Live positions

- **Who:** `ViewLiveLocations` in the chosen site. The list of sites also needs `ViewLocations`.
- **Shows:** the people who share right now, with coordinates, accuracy, time, break and end of the shift. An old or inaccurate
  position says so in words. There is no map and no link to one, because a position never leaves the installation.
- **Looks:** each one is recorded for the people on the board (ADR-0074), so nothing is read before a site is chosen, and
  nothing while the page is not visible. For somebody with a single site the page opens that one.
- **Live:** the stream says only that something has changed, and the board is read again. When the connection, the right or the
  session is gone, the positions disappear at once. They are never in the cache of the queries.
- **API:** `GET /dispatch/live`, `GET /dispatch/live/stream`.
- **Tests:** `liveBoard.test.tsx`, `liveLocation.spec.ts`, `screens.spec.ts`, `problems.test.tsx`.

## `/admin/location-sharing` Rules for live positions

- **Who:** `ManageOrgSettings` for the whole organization. **API:** `GET`, `PUT` and `DELETE /location-sharing-policy`.
- **Fields:** purpose, who can look, seconds between two positions (15 to 900) and hours to keep a position (1 to 720). All are
  required, and nothing is suggested for the first decision.
- Without a decision the page says that nothing is collected. A new decision stops the intake until each person agrees to it.
  Withdrawing asks first and ends every session (ADR-0074). A change by somebody else in the meantime is not overwritten.
- **Tests:** `sharingPolicy.test.tsx`, `screens.spec.ts`, `SharingPolicyTests`.

## `/settings/translations` Translations

- **Who:** `ManageOrgSettings` for the whole organization.
- **Settings:** translation is off at first, and the page says so. It asks for the language of the originals, the languages
  to translate into, the server and its key, and whether a person approves every translation. A stored key is never shown.
  The page names what never goes to the server (ADR-0070).
- **`?tab=glossary`:** terms with their words. Changes are kept on the page until they are published together as the next
  version. A version that somebody else has published in the meantime is not overwritten.
- **`?tab=review`:** the 100 oldest translations that wait for a person, also those that the server could not make. The
  original stands beside the translation, and the person approves it as it is or with a corrected text. A changed number, unit,
  code or name is refused beside the corrected field. When a translation does not wait any more, only what the person wrote stays.
- **API:** `GET` and `PUT /orgs/{orgId}/settings/translations`, `GET` and `POST /orgs/{orgId}/settings/translations/glossary`,
  `GET /orgs/{orgId}/translations/review`, `POST /orgs/{orgId}/translations/{id}/approve`.
- **In other pages:** a request, a work order, its report and its comments show the text in the language of the reader, with a
  label and a button for the original. A page asks `POST /orgs/{orgId}/translations/read`, and a failed translation is tried again
  with `POST /orgs/{orgId}/translations/{id}/retry`. After an error or a change of the original only the original stands there.
- **Tests:** `translations.test.tsx`, `reviewTranslations.test.tsx`, `translatedText.test.tsx`, `screens.spec.ts`, `problems.test.tsx`, `TranslationSettingsTests`.

## `/suggestions` Suggestions for work, `/suggestions/new` New suggestion

- **Who:** `ManageWorkOrders`. A suggestion shows only to those who may plan work at its site. A category with sensitive content
  shows it only to the team that handles it.
- **List:** title, state, how far the machine came, source, site and time. The address keeps the filter for the state.
- **Start:** from text, from a recording or from a picture. The last two need `CreateRequests` as well, because the files belong to
  requests. The machine never guesses the site. The words of a recording are corrected first, and the corrected ones are the source.
- **Also started from:** a finding without work and an alarm of a measurement without work. When there is work by then, the way leads
  to that work.
- **API:** `GET` and `POST /orgs/{orgId}/suggestions`, `/orgs/{orgId}/transcripts`, `/orgs/{orgId}/request-catalog/files`.
- **Tests:** `suggestions.test.tsx`, `assistance.spec.ts`, `screens.spec.ts`, `problems.test.tsx`, `SuggestionTests`.

## `/suggestions/:id` One suggestion, `/suggestions/:id/edit` Correct the suggestion

- **Who:** `ManageWorkOrders` at the site. A suggestion from a finding needs `ViewWorkOrders` too, one from an alarm `ViewAssets`.
- **Source:** the words, the picture or the way to the finding, with the version that the machine read. A source that has changed since
  blocks the approval, and the page says to start a new suggestion.
- **Fields:** each one names its origin (source, machine or person), how sure it is and what was proposed before. A field below 80 %
  carries the words "Uncertain, check it", never only a color.
- **Asset:** when two fit or the match is uncertain, nothing is chosen beforehand and the approval waits for the choice.
- **Fault:** symptom, suggested class, grounds and confirmed cause stand apart. The confirmed cause cannot be filled in here.
- **Preview:** team, department, possible person, start and expected end. It assigns nobody and books nothing.
- **Approve:** nobody is assigned unless the planner names a person, a team or a department, or books a person at a time. The rules for
  new work are asked here as well. Afterwards the work opens.
- **Reject:** needs a reason and makes no work. A decided suggestion shows the decision and the way to the work, and cannot be corrected.
- **API:** `GET` and `PUT /orgs/{orgId}/suggestions/{id}`, `GET .../preview`, `POST .../approve`, `POST .../reject`.
- **Tests:** `suggestion.test.tsx`, `suggestionDecision.test.tsx`, `assistance.spec.ts`, `screens.spec.ts`, `problems.test.tsx`,
  `SuggestionDraftTests`, `SuggestionAssetTests`, `SuggestionSourceTests`.

## `/manuals` Manuals

- **Who:** `ViewAssets` reads. `ManageCategories` for the whole organization adds a manual.
- **List:** every edition with its brand and model, whether it is in force, the days and the file with the state of its check. An
  edition is in force, in force until the next one starts, not in force yet, ended, replaced or withdrawn, and the page says so in words.
- **Search and filter:** by title, brand or model, and by whether an edition is in force. Both stand in the address.
- **New manual:** title, brand, model, edition, the first day in force, and if known the first day out of force and the number of pages.
- **API:** `GET` and `POST /orgs/{orgId}/manuals`.
- **Tests:** `manuals.test.tsx`, `screens.spec.ts`, `problems.test.tsx`, `ManualTests`.

## `/manual-suggestions/:id` Steps from a manual

- **Who:** `ManageWorkOrders` in the site of the asset. It opens from the files of the asset. There is no list of them.
- **States:** the server still reads, the help is off, it failed, no step has a page and a quote, or steps were found. While the server
  reads, the page asks again by itself.
- **Steps:** each with the edition, the page and the quote, and in words whether anybody compared the quote with the manual. The
  manual can always be opened from here.
- **Copy:** with `ManageCategories` for the whole organization, chosen steps go into a new draft or into the draft of a procedure in
  use. No step is chosen in advance, it works once for each suggestion, and nothing is published. Others see who can copy. The steps
  of a manual that ended can only be read.
- **API:** `GET /orgs/{orgId}/assets/{id}/manuals`, `POST /orgs/{orgId}/manual-suggestions`, `GET /orgs/{orgId}/manual-suggestions/{id}`,
  `POST .../{id}/copy`.
- **Tests:** `manualSteps.test.tsx`, `manuals.spec.ts`, `screens.spec.ts`, `problems.test.tsx`, `ManualSuggestionTests`, `ManualCopyTests`.

## `/manuals/:id` One edition of a manual

- **Who:** `ViewAssets` reads. `ManageCategories` for the whole organization changes, and sees the procedures.
- **File:** one PDF for each edition. It opens only after the check, and before that the page says what holds it back.
- **Next edition:** only from the newest one. The edition before it ends when the next one starts.
- **Withdraw:** needs a reason, takes the edition out of force at once and cannot be undone. The page shows when and why.
- **Editions:** all of the same manual. **Procedures:** the drafts and published versions with steps from this edition, and which of
  them wait for a review (ADR-0086).
- **API:** `GET /orgs/{orgId}/manuals/{id}`, `POST .../editions`, `POST .../withdraw`, `POST .../files`, `GET .../procedures`.
- **Tests:** `manuals.test.tsx`, `screens.spec.ts`, `problems.test.tsx`, `ManualTests`.

## `/insights/new` What would be sent for an explanation

- **Who:** `ManageWorkOrders` at the site for a measurement and an inspection. A report needs only the rights that open it.
- **Way in:** "Look for explanations" at a measurement, at an open report and at an inspection, only while the organization has
  explanations turned on. The address carries the source and the filter that the person saw: `measurement`, `inspection` or `report`,
  with `from`, `to`, `site`, `team` and `asset`.
- **Preview:** the source as a link, the days, the unit, the filter, the time at which the data was read, the facts, the questions
  without an answer, and word for word the text that would be sent. There is no field for a question.
- **Start:** only the button at the end sends it. With too little data, or with sensitive data that stays here, there is no button and
  the page says why. When the data has changed since, nothing is sent and the page reads the data again on request.
- **API:** `POST /orgs/{orgId}/insights/preview`, `POST /orgs/{orgId}/insights`. Only an administrator can read the settings, so the
  page asks `GET /orgs/{orgId}/insights/offer`, which tells every member whether explanations are on (ADR-0085).
- **Tests:** `newInsight.test.tsx`, `screens.spec.ts`, `problems.test.tsx`.

## `/insights/:id` One explanation

- **Who:** only the person who started it, as long as that person can see the source.
- **Shows:** the source as a link, the days, the unit, the filter, the time of the data, the model and the version of the instructions.
- **Facts and explanations:** two parts with headings of their own. The second one says in words that a machine made it and that nobody
  has checked it, never by color alone. Questions without an answer are listed as unanswered.
- **States:** waiting, failed, thrown away, switched off and withheld are each said in words, and the facts stay. A waiting page looks
  again by itself. When explanations are switched off in the organization, the page says so and shows nothing else.
- **Edit, reject, accept as a note:** only while the answer is there and nobody has decided. Rejecting needs a reason. The dialog for
  accepting says first that no work order, no task, no closure and no change in the building comes from it.
- **In the way:** when the data has changed since, the dialog says so and leads to a new explanation. When somebody has decided
  already, it loads that decision. A decision is final, and the page leads to a new explanation.
- **API:** `GET` and `PUT /orgs/{orgId}/insights/{id}`, `POST .../accept`, `POST .../reject`.
- **Tests:** `insight.test.tsx`, `insightDecision.test.tsx`, `screens.spec.ts`, `problems.test.tsx`, `InsightTests`.

## `/settings/assistance` Machine help

- **Who:** `ManageOrgSettings` for the whole organization.
- **Settings:** writing down recordings and drafting work are turned on apart. Each has its own server and key, and both are off at
  first, which the page says. Explanations of data are a third switch, also off at first. They use the server for drafts, so that
  needs an address then, also while it drafts nothing (ADR-0085). A stored key is never shown, only that there is one. An address that the operator has not approved is
  refused beside its field (ADR-0080).
- **Steps from manuals:** a switch of their own, off at first. It uses the server for drafts and needs only its address. While it is
  off, the page says that no steps are suggested and that manuals can still be kept and opened (ADR-0086).
- **What may leave the installation:** the page names what each server gets. Content in a sensitive category, or without a category,
  stays here until the organization allows it.
- **API:** `GET` and `PUT /orgs/{orgId}/settings/assistance`.
- **Tests:** `settings.test.tsx`, `screens.spec.ts`, `problems.test.tsx`.

## `/admin/organization` Organization

- **Who:** `ManageOrgSettings`. Every member sees the name and the logo in the navigation.
- **Settings:** name, language and time zone. The language and the time zone apply to people who have not chosen their
  own. The short name cannot change. A change by somebody else in the meantime is not overwritten.
- **Reports:** the days in which a second fault of the same kind at the same asset counts as repeated, from 1 to 365.
- **Logo:** JPEG, PNG or WebP up to 20 MB. A new one replaces the one before.
- **Personal data:** a text of up to 2,000 characters about how long and why the organization keeps data. Everybody reads
  it in `/profile/data`. The product itself promises no period.
- **First steps:** logo, locations, members, categories and assets, each with a link and whether it is done.
- **Next steps:** a button brings back the list on the overview after somebody has hidden it.
- **Tests:** `organization.test.tsx`, `files.spec.ts`, `screens.spec.ts`, and the installation test for the logo.

## `/admin/personal-data` Personal data requests

- **Who:** `ManagePersonalData`, which only an administrator of the organization has.
  **API:** `GET /orgs/{orgId}/personal-data-requests`, `POST .../{id}/approve`, `POST .../{id}/reject`.
- **List:** person, former member or not, kind, details, time, state, reason, and what was cleared, waits or stays. A filter
  for the state and the page stand in the address.
- **Actions:** approve or reject an open request, each with a reason (required, up to 1,000 characters) that the person reads. The dialog says
  first what an approval does.
- **Approved deletion:** clears the personal fields that this organization holds, at once for a former member, otherwise
  when the membership ends. It cannot be undone. Work history and audit trail stay and show a neutral name.
  A file of people that waits for its confirmation and names the person has to be checked again.
- **Approved correction:** changes nothing by itself. The administrator corrects the data where it is kept.
- **Refused:** the own request, a request that was already decided, a changed version, a request of another organization.
- **Side effect:** a mail that says that there is an answer, but not which one.
- **Tests:** `personalData.test.tsx`, `personalData.spec.ts`, `screens.spec.ts`, `PersonalDataTests`.

## `/admin/categories`

- **Who:** the navigation shows it with `ManageCategories`, which only an administrator of the organization has. The list
  itself answers everybody with `ViewAssets`.
- **Fields:** saved in one step, in the order of the list. A field gets its key once, from its first label, and nobody
  sees it. The key of a removed field is not used again.
- **Remove:** a field without values disappears. One with values becomes inactive, keeps them and can be restored.
- **Refused:** a code in use, another type or unit for a field with values, a choice without options or with the same
  option twice.
- **Unsaved choice:** as with the roles. When another person changed the category meanwhile, saving is refused and the
  list can be read again.
- **Tests:** `categories.test.tsx`, `categories.spec.ts`, `screens.spec.ts`.

## `/admin/request-catalog` Request catalog

- **Who:** `ManageCategories`. The navigation shows it in the administration.
- **Services:** filters for search, state and category stand in the address. Each row says whether the service is published,
  only a draft or archived.
- **Categories:** the tree with parent, order and picture. A category can be made confidential, with at least one team. The
  dialog says that this cannot be undone and that administrators and planners are shut out too, and asks once more.
- **Refused:** a parent below the category itself, more than five levels, and a confidential category without a team.
- **Tests:** `requestCatalog.test.tsx`, `catalog.spec.ts`, `screens.spec.ts`, `RequestCatalogTests`.

## `/admin/request-routing` Request rules, `/admin/request-routing/preview` Try the rules, `/admin/request-routing/versions/:number` One version

- **Who:** `ManageCategories`. The navigation shows it in the administration.
- **Rules:** the list shows them in their order, which changes by dragging or with the keyboard. A rule has conditions (site,
  category, service, asset, department, answers in the form) and a result (person, team or department, estimated time, and up
  to five approvers in order, each with the minutes for a decision). The rule with the most conditions decides, then the
  higher place.
- **Saving and publishing:** saving keeps a draft. Publishing makes a new version that counts for new requests; requests that
  were sent before keep theirs. The published versions can be read.
- **Refused:** a fault stands at its rule and its field. Two rules that contradict each other are both named, and each name
  leads to its rule.
- **Conflict:** when somebody else has saved, the own rules stay on the page. The dialog shows what is different and asks
  whose rules count.
- **Try the rules:** a made-up request with a site, a category and, if wanted, a service, answers, an asset and a department.
  The page names the rule that decides, why, and who has to agree. It says when no rule fits. It changes nothing.
- **Tests:** `requestRouting.test.tsx`, `routing.spec.ts`, `screens.spec.ts`, `RequestRoutingTests`.

## `/admin/request-catalog/:id` One service, `/admin/request-catalog/:id/draft` Its draft, `/admin/request-catalog/:id/preview` Preview

- **Service:** category, sites, departments, order and picture count at once. The form is published as a new version, and a
  published version is only read. Archiving takes the service out of the portal.
- **Draft:** sections, fields and conditions. The faults of the last save stand at their place and in a list that leads there.
  A kind of field that a request cannot keep is not offered.
- **Preview:** the saved draft for a site, a role and a department, as the server answers it. Nothing is stored.
- **Conflict:** when somebody else has saved, the page shows the differences. The person goes on editing, takes the other
  draft or overwrites it. Nothing that was typed is lost before that.
- **Unsaved:** leaving a changed draft asks first.
- **Tests:** `requestCatalog.test.tsx`, `catalog.spec.ts`, `screens.spec.ts`, `RequestDefinitionTests`.

## `/admin/request-categories`

- **Who:** the navigation shows it with `ManageCategories`. Everybody who can ask for something reads the list.
- **Priority:** what a new request of the category starts with.
- **Evidence:** a photo, a closure code and a least time that work of the category needs before it is delivered.
- **Refused:** a name in use, also by an inactive category.
- **Tests:** `workCatalog.test.tsx`, `screens.spec.ts`.

## `/admin/calendars`

- **Who:** `ManageSla`, so only an administrator of the organization.
- **Use:** the hours of each weekday, the days without work and the time zone. Targets count only this time.
- **Versions:** a draft is changed, deleted or published. A published version stays as it is. A change begins a new version,
  and a calendar has at most one draft.
- **Refused:** a week without hours, periods that overlap, and a line that is no day.
- **Tests:** `calendars.test.tsx`, `screens.spec.ts`.

## `/admin/sla`

- **Who:** `ManageSla`, so only an administrator of the organization.
- **Use:** for each priority the time for the first response and for closing, the working hours that count, and the
  reasons for holding work that stop the clock. A site can have targets of its own.
- **Versions:** as with the working hours. Work keeps the version that was in force when it began.
- **Refused:** a time that is not written as hours and minutes, a response without a time for closing, and a closing time
  that is shorter than the response.
- **Empty:** without published working hours nothing can be added, and the screen says so.
- **Tests:** `policies.test.tsx`, `screens.spec.ts`.

## `/admin/escalations`

- **Who:** `ManageSla`, so only an administrator of the organization.
- **Use:** up to three levels, each with a percentage of the time for closing and the people who hear about it. A site
  can have levels of its own, and they replace those of the organization.
- **Handover:** a level can also give the work to one team or one person. That happens after the people were told. A site
  offers only its own teams and the people who may work there, and another scope takes the choice away.
- **Running work:** keeps the levels that were in force when it began. The screen says so.
- **Refused:** percentages that do not rise, a level without recipients, and a second set for the same scope.
- **Tests:** `escalations.test.tsx`, `screens.spec.ts`.

## `/admin/imports`

- **Who:** `ImportData`, so only an administrator of the organization. Everybody else gets no entry in the navigation,
  and the page says that it is not allowed.
- **Use:** a person chooses the type of data, the site and a CSV file. The template has all fields as headers. Known
  headers are matched, and every other column gets a field or is left out. The preview shows the counts and the faulty
  and skipped rows with the reason, never with a value of the file (ADR-0026).
- **Apply:** possible only when no row is faulty and at least one is new. The result leads to the new records.
- **New preview:** any change of the type, the site, the file or a column takes the preview away. So does the server
  when the preview is too old or something behind it has changed. The page can then check the same file again.
- **Lost connection:** the page looks whether the import has finished. If it cannot tell, it says so and shows no
  success. A new try sends the same `Idempotency-Key`, so no record is created twice.
- **Private:** nothing of the file stands in the address or stays in the browser. Loading the page again starts anew.
- **Tests:** `csvHeaders.test.ts`, `imports.test.tsx`, `imports.spec.ts`, `screens.spec.ts`.

## `/integrations` Integrations

- **Who:** people with `ManageIntegrations`, which counts for the whole organization only.
- **List:** each connection with the outside system, its sites, what it may do, and its state in words with the day of the end. A
  person who may not see places reads how many sites there are. Each row also leads to its failed entries.
- **Sections:** links at the top lead to what came in, what went out, the part numbers and the people.
- **New connection:** name, system, what it may do, sites and days. The dialog says that sites and rights never change afterwards.
  "Read costs" can only be chosen together with "Read data sets". Booking costs in a ledger and sending availability and certificates each
  say in words what leaves or comes in. The key is shown once, and Escape does not close that dialog.
- **API:** `GET` and `POST /integrations/connectors`, `GET /integrations/events` for the number of failed entries.
- **Tests:** `connections.test.tsx`, `screens.spec.ts`.

## `/integrations/events` What came in

- **Who:** as above.
- **List:** orders, price lists, stock, availability and certificates of the outside systems. The filters by state and connection stand in
  the address. A version that comes again counts once and gets no row of its own; an older one that comes late is marked "Out of order".
- **One entry:** opens in a dialog with its state in words, the reason of a failure and the fields that did not fit. The content is plain
  text: never HTML, and no address in it can be opened.
- **Failed:** "Replay" tries it again, "Dismiss" asks first and closes it without applying it. Somebody else was faster: the dialog says
  so and shows the new state.
- **API:** `GET /integrations/events`, `GET …/{id}`, `POST …/{id}/replay`, `POST …/{id}/dismiss`.
- **Tests:** `events.test.tsx`, `screens.spec.ts`.

## `/integrations/deliveries` What went out

- **Who:** as above.
- **List:** the messages to the outside systems, with filters by state and connection in the address. A failed message says when it is
  tried again, or that a person has to send it.
- **One message:** its content, the reason of a failure and the answer of the other system, all as plain text. "Send again" puts a failed
  message into the queue.
- **API:** `GET /integrations/deliveries`, `GET …/{id}`, `POST …/{id}/replay`.
- **Tests:** `deliveries.test.tsx`, `screens.spec.ts`.

## `/integrations/sku-reviews` Part numbers

- **Who:** as above. Choosing a part needs `ViewStock` as well; without it the page says so.
- **List:** the numbers of outside systems that do not fit the parts here, each with its reason in words and our number beside it. The
  filter by state stands in the address; the ways to this page lead to what waits for a decision.
- **One number:** both numbers beside each other. A person searches the part and links it, or marks the number as not needed. A link works
  from the next price list on.
- **Changed in the meantime:** nothing is decided. The dialog reads only this number again, shows its new state,
  forgets the chosen part, and the person decides again. The list is read again when the number has another state or is gone.
- **API:** `GET /integrations/sku-reviews`, `GET …/{id}`, `POST …/{id}/map`, `POST …/{id}/dismiss`.
- **Tests:** `reviews.test.tsx`, `integrations.spec.ts`, `screens.spec.ts`.

## `/integrations/people` People of outside systems

- **Who:** people with `ManageIntegrations`. Choosing a member needs `ViewMembers` as well; without it the dialog says so.
- **List:** each number of an outside system with the member it stands for. The filter by system stands in the address.
- **New match:** the system, the number there and a member. Only systems whose open connection may send availability and certificates
  can be chosen. Afterwards a link leads to the entries that came before the match and wait for a decision.
- **Removal:** asks first and says that the absences and certificates of this number go with it, and that the system can send them again
  after a new match.
- **API:** `GET` and `POST /integrations/people`, `DELETE /integrations/people/{id}`, `GET /integrations/connectors`, `GET /members`.
- **Tests:** `outsidePeople.test.tsx`, `outside-people.spec.ts`, `screens.spec.ts`.

## `/integrations/:connectorId` Connection

- **Who:** as above.
- **Shows:** state, system, sites and rights, which are fixed.
- **Key:** "Replace the key" names the effect first: the old key stops at once. The new key is shown once.
- **Messages:** the address as plain text and the events that are told. A new address always gets a new secret, which is shown once.
  "Send a test message" puts one into the queue. "Stop the messages" deletes the address and its secret after a question.
- **Records:** "Fetch now" answers with five numbers: applied, repeated, out of order, failed and skipped. The comparison names the kind of
  each difference in words and says when its list is cut. Both only stand there while the connection may send something.
- **Closing:** asks first and names what ends. A closed connection stays readable and offers nothing to change.
- **API:** `GET /integrations/connectors/{id}`, `POST …/{id}/key`, `PUT …/{id}/webhook`, `POST …/{id}/sync`,
  `GET …/{id}/differences`, `POST …/{id}/revoke`, `POST /integrations/test`.
- **Tests:** `connection.test.tsx`, `integrations.spec.ts`, `screens.spec.ts`.

## `/admin/closure-codes`

- **Who:** the navigation shows it with `ManageCategories`. Everybody with `ViewWorkOrders` reads the list.
- **Use:** a technician chooses an active code when the work is delivered. Whether one is needed stands in the category.
- **Inactive:** nobody can choose the code any more. Delivered work keeps it.
- **Refused:** a name in use, also by an inactive code.
- **Tests:** `workCatalog.test.tsx`, `screens.spec.ts`.

## `/admin/failure-modes`

- **Who:** the navigation shows it with `ManageCategories`. Everybody with `ViewAssets` reads the list.
- **Use:** the way in which an asset broke is chosen with an unplanned downtime.
- **Inactive:** nobody can choose the failure mode any more. Recorded downtimes keep it.
- **Refused:** a name in use, also by an inactive failure mode.
- **Tests:** `reliability.test.tsx`, `screens.spec.ts`.

## `/admin/work-types`

- **Who:** the navigation shows it with `ManageCategories`. The list answers everybody with `ViewWorkOrders`.
- **Built in:** fifteen types that every organization has. The interface translates their names, so the search sends the
  keys of the matching ones with the text. They cannot be renamed.
- **Refused:** a name in use, and deactivating the type that every request starts with.
- **Field rules:** the menu of an active type leads to `/admin/work-types/:id/rules`. A banner names each type whose
  published rules do not fit any more, because a category, a team or a person changed later. The page of the request
  categories shows the same banner.
- **Tests:** `workCatalog.test.tsx`, `fieldRules.test.tsx`, `screens.spec.ts`.

## `/admin/work-types/:id/rules` Field rules of a work type

- **Who:** `ManageCategories` for the whole organization.
- **Use:** what work of the type asks for at each stage: new work, start, each step and hand-in. Each stage offers only the
  conditions that it can have (ADR-0046).
- **Draft:** every change is saved at once in the draft. A draft can be incomplete. The faults stand at the condition that
  they belong to, and publishing stays off until they are gone.
- **Versions:** work keeps the version that it was created with. Each published version can be read.
- **Refused:** publishing with a fault, or against a category that takes any photo while the rules want the camera. Somebody
  else's change of the draft first: the page offers to load it.
- **Tests:** `fieldRules.test.tsx`, `screens.spec.ts`.

## `/procedures`

- **Who:** `ManageCategories` for the whole organization reads and writes. `ManageWorkOrders` at any place reads, and sees only
  what is published. The navigation shows the page to both.
- **Use:** the procedures of the organization by title, code, sector, sub sector, kind of equipment, kind of work and state
  (draft, published, archived). The code tells two procedures with the same title apart. The menu of a row edits, copies,
  archives and brings back.
- **Ready forms:** a link leads to `/ready-forms`, also from the empty list for
  whoever writes the library. A copy of a ready form names its origin. While the
  title of a new procedure is typed, up to three ready forms that fit are shown below it, with the
  number of all that fit. They open in a tab of their own, and
  neither the focus nor the text changes.
- **Copy:** a copy is a draft of its own. It takes the steps and questions, never answers, files or people of earlier work.
- **Refused:** a code in use, and a change of an archived procedure.
- **Tests:** `procedures.test.tsx`, `gallery.test.tsx`, `procedures.spec.ts`, `screens.spec.ts`.

## `/procedures/:id`

- **Who:** as in the list. Whoever only reads sees the details and the versions, without the draft.
- **Use:** the details with the ready form that it was copied from, the faults of the draft, and every published version with its number and time. Each version can be tried
  out and copied.
- **Publishing:** asks once and says that a version can no longer be changed. A draft with faults cannot be published.
- **Tests:** `procedures.test.tsx`, `procedures.spec.ts`.

## `/procedures/:id/edit`

- **Who:** `ManageCategories` for the whole organization. An archived procedure has to be brought back first.
- **Use:** sections and fields of every kind, their instructions, conditions, limits, expected range and stage. A handle sorts
  sections, fields and options by dragging, and by keyboard: Space or Enter starts, the arrow keys move, Escape ends. A screen
  reader hears each step. A field gets into another section through its own form.
- **Last control of the work:** another form that somebody else fills in when the work is finished. It can stay empty.
- **Faults:** they come from the check of the server at the last save. They stand at their field and in a list that leads there.
- **Conflict:** when somebody else has saved the draft, the page shows what is different. Nothing is overwritten before the
  person decides, and nothing typed is lost. A new title of the procedure alone is no conflict.
- **Unsaved work:** it is kept in the session storage of the tab, for the same person and organization only. After the end of a
  session the editor offers it again. A save, discarding it, leaving without saving and every deliberate exit remove it.
- **Removing:** the page asks first when a section has fields, or when a condition asks for the field or option.
- **Focus:** after the last condition is removed the focus stays at that part of the form, or goes to the heading of the field when
  the part goes away.
- **Full storage:** when the browser cannot keep unsaved work in the tab, the page says so until it can, or until the draft is saved.
- **Files of the procedure:** pictures, PDF documents and MP4 videos, at most 20 MB each and 100 per procedure. Both limits
  stand at the upload. A file shows the state of its check, and which fields of the draft use it. Deleting asks first. A file that
  the draft in the editor uses is not offered for it, and the server refuses one that the saved draft or a version uses.
- **Steps from a manual:** a field that was copied from a manual names the edition, the page and the quote. When a manual ended, a
  list at the top says what happened to it and which steps wait. The person compares them, corrects the draft, saves it and
  confirms the review. Publishing with an open review leads there. When the draft or a manual changed meanwhile, both are read again.
- **Contents of a step:** a note, a web address, a document, a video, a responsible role or person, and an asset. The picture is a
  field of its own that asks nothing, and its label is the text for people who cannot see it. Pictures and other files appear in
  the order of the fields.
- **A look at the contents:** a step with a document or a video can ask that whoever hands the inspection in confirms the look at it.
- **Web address:** it has to start with `https://`. When the person leaves the input, and before saving, it is written in its plain
  form: `xn--` for international names, percent form for other letters. A text that is no such address stays as typed.
  An address that is too long is not cut: the input says how long it is and how long it can be.
- **Tests:** `procedureEditor.test.tsx`, `manualReview.test.tsx`, `manuals.spec.ts`, `procedureFiles.test.tsx`, `webAddress.test.ts`, `procedureDraft.test.ts`, `procedures.spec.ts`.

## `/procedures/:id/preview`

- **Who:** the draft with `ManageCategories` for the whole organization, a version (`?version=2`) for everybody who reads it.
- **Use:** the form in one narrow column, as on a phone. The server evaluates every answer: what is shown, what is required and
  what is wrong. No work, no notification and no file is made.
- **Contents:** pictures, notes, documents, videos, web addresses, the responsible role or person and the asset stand below their
  question. A file that is not checked, or that is gone, says so instead. A web address says that it leaves the application.
- **Video:** it is read only after a press on its button, with the progress and a way to stop. Then the player gets the focus. The
  video never starts by itself, and it starts without sound. The memory is released when the page is left.
- **Refused:** a draft with faults. The page leads to the editor.
- **Tests:** `procedurePreview.test.tsx`, `stepContents.test.tsx`, `procedures.spec.ts`.

## `/procedures/:id/hold-rule` Hold batches back

- **Who:** `ManageCategories` for the whole organization. The page of a published procedure leads there.
- **Fields:** when an inspection holds a batch back, the question that names the batch, the question that names the product, and
  the title of the isolation work. Only text and barcode questions of the published version can be chosen.
- A question that a newer version does not have any more has to be chosen again. Without such a question the page says what to do.
- When two people change the rule, the second one loads the current version. **Tests:** `quality.test.tsx`, `screens.spec.ts`.

## `/ready-forms`

- **Who:** as `/procedures`.
- **Use:** the forms that ship with the application, by words, sector, sub sector, kind of equipment, kind of work and language.
  The filters and the page stand in the address. Title, code, description and sub sector tell two forms with the same title apart.
  With more than 100 forms a sentence says that the choices of the filters are not complete.
- **Tests:** `gallery.test.tsx`, `gallery.spec.ts`, `screens.spec.ts`.

## `/ready-forms/:code`

- **Who:** as `/procedures`. Only `ManageCategories` for the whole organization sees the button that copies.
- **Use:** the details, all steps and questions, and the phone preview of one form, in the language of the address. The preview
  stores nothing. The way back to the list keeps its filters and its page.
- **Copy:** asks for language, title and code, and leads to the new draft. Without a title the copy takes the one of the form.
- **Conflict:** when the form is newer than the one on the page, nothing is copied. The page shows the newer form first.
- **Repeat:** after a lost connection the same request is sent again and makes no second copy.
- **Tests:** `gallery.test.tsx`, `gallery.spec.ts`, `screens.spec.ts`.

## `/forms`

- **Who:** as `/procedures`.
- **Use:** the published procedures that are in use, to try them out. It shows the same data as `/procedures`.
- **Tests:** `procedures.test.tsx`, `screens.spec.ts`.

## `/admin/templates`

- **Who:** the navigation shows it with `ManageCategories`. Whoever plans work reads the active ones in the form.
- **Use:** a template fills the subject, description, type, priority, estimate and department of new work and brings its
  procedure. The form asks first when that would replace something. Later changes of the template do not reach the work.
- **Procedure:** a published one that is in use. New work gets its newest version. An archived one stays, with a note.
- **Follow-ups:** a question of the newest version and the template for the work that can follow. Pictures are left out,
  because nobody answers them. The follow-ups of a procedure come back when another one was only tried in the dialog.
- **Inactive type:** the template keeps it, but the form leaves the type empty.
- **Materials and cost:** parts with a quantity, a spare quantity and whether each piece needs its serial number, the
  expected cost with its currency, a document of the newest version of the procedure, the usual vendor, and whether the work
  waits for its parts. New work gets a copy. The expected cost is an estimate and never a cost.
- **Hidden:** parts need `ViewStock`, the expected cost `ViewStockCosts` and the vendor `ViewVendors`. Without the right the
  dialog says that the value is hidden and leaves it out of what it sends, so the template keeps it.
- **Refused:** a name in use, also by an inactive template, an inactive type, and follow-ups that lead back to the template.
  The reason stands at the follow-ups, and all entries stay.
- **Tests:** `templates.test.tsx`, `templateMaterials.test.tsx`, `materials.spec.ts`, `screens.spec.ts`.

## `/admin/invitations` Invitations

- **Who:** `AssignRoles`. A site administrator sees and gives only roles of the own sites and never the role
  `OrgAdmin`. **API:** `GET` and `POST /orgs/{orgId}/invitations`, `POST .../{id}/resend`, `POST .../{id}/revoke`.
- **List:** address or phone number with state, roles, end of validity, who invited. Search by both, filter for the state, 25 rows on
  each page. Search, filter and page stand in the address of the page.
- **Fields:** email address (required) and at least one role.
- **By text message:** only when the installation sends them (`GET .../invitations/options`). A phone number with its
  country then takes the place of the address. A browser that has the Contact Picker offers the contacts: the person
  chooses one, and the page gets only the numbers of this one. After a refusal, and in every other browser, the number is
  typed.
- **Actions:** only for an open or expired invitation. Send again gives a new link for 7 days and ends the old one.
  Withdraw asks first.
- Side effect: a mail or a text message in the language of the organization. The page then names the address or number.
- **Refused:** a member of the organization, an address with an open invitation, an inactive site.
- **Tests:** `invitations.test.tsx`, `invitations.spec.ts`, `screens.spec.ts`, `InvitationTests`, `PhoneTests`.

## `/invitations` and `/invitations/accept` Accept an invitation

- **Who:** everybody who holds the link. **API:** `POST /invitations/accept`, then `POST /auth/organization` for a person
  who is signed in already.
- **The code** stands behind the `#` of the link, so it reaches no server log and no other site.
- **New person:** name and password. The account is signed in at once.
- **Existing account:** signs in first and then joins. The sign-in page hands the code over behind the `#`. An external
  provider does not keep it; the person opens the link in the mail again.
- **Signed in with another account:** refused, with a button to sign out.
- **`/invitations`** takes the pasted link, for a mail program that cannot open it.
- A used, expired, withdrawn, replaced or unknown code gives one and the same answer.
- **Tests:** `invitations.test.tsx`, `invitations.spec.ts`, `screens.spec.ts`, `InvitationTests`.

## `/invitations/phone` Name an address after a text message

- **Who:** everybody who holds the link of a text message. **API:** `POST /invitations/address`.
- **Field:** email address (required), because an account needs one. The invitation goes there and is accepted at
  `/invitations/accept`. This page opens no account and gives no membership.
- **The code** stands behind the `#`, like the code of every invitation.
- The answer is the same for every address. It does not tell whether the address can be used.
- **Refused:** a withdrawn, accepted, replaced or unknown link with one and the same answer; a second try within a minute;
  more tries than the limit of a day.
- **Tests:** `invitations.test.tsx`, `screens.spec.ts`, `PhoneTests`.

## `/admin/join-requests` Requests to join

- **Who:** `AssignRoles`. A site administrator sees and decides only requests and links of the own sites.
  **API:** `GET /orgs/{orgId}/join-requests`, `POST .../{id}/approve`, `POST .../{id}/reject`,
  `GET` and `POST /orgs/{orgId}/join-links`, `POST .../{id}/revoke`.
- **Withdrawn:** the person has closed the account. The request keeps neither name nor address.
- **Requests:** name, address, confirmed phone number and state, the role and site asked for, time. Search by name or address, filter for the
  state, 25 rows on each page. All three stand in the address of the page.
- **Actions:** approve or reject an open request, each after a question.
- **Links:** role and site, state, end of validity, how often used. Their page does not stand in the address.
- **Create a link:** site and role (required, only `Requester` or `Technician`), 1 to 90 days, 1 to 1000 requests. The
  link and its QR code are shown once, because the server keeps only a hash of the code.
- Withdrawing a link asks first. Requests that were already sent stay open.
- Side effect: a mail to the person after an approval, none after a rejection.
- **Refused:** a request that somebody else has decided, a changed version, an inactive site.
- **Emails of the links:** a new organization writes to few addresses in its first days. When the limit is reached, only
  this page says so. The page of the guest answers as always. **API:** `GET join-links/mail-limit`.
- **Tests:** `join.test.tsx`, `join.spec.ts`, `screens.spec.ts`, `JoinTests`.

## `/register`, `/register/confirm` and `/organizations/new` Open an organization

- **Who:** everybody, when the operator has set `Onboarding__Enabled`. Otherwise `/register` says that it is closed, and
  the sign-in page and `/organizations/select` have no link to it.
- **`/register`** takes an email address. The answer is the same for every address.
- **`/register/confirm`** is what the mail opens. A new person gives name and password. A person with an account proves
  the password and the second factor, because a mailbox alone must not open an account.
- **`/organizations/new`** asks for name, field of work, time zone and first site. Open invitations to the confirmed
  address stand first. The key of the attempt stands in the address, so loading the page again or trying again after a
  lost connection shows the same organization. The end shows the short name for signing in.
- **Two people in one browser:** the active session counts. A registration of somebody else is ended and said so. A
  person without a session ends the registration with a button.
- **API:** `GET` and `POST /registration`, `POST /registration/preview`, `POST /registration/confirm`,
  `GET /onboarding`, `POST /onboarding/organizations`, `POST /onboarding/invitations/{id}/accept`,
  `POST /onboarding/end`.
- **Refused:** no confirmed address, a used or expired code, too many organizations of one person.
- **Tests:** `onboarding.test.tsx`, `onboarding.spec.ts`, `screens.spec.ts`, `OnboardingTests`.

## `/admin/guest-links` Links for guests

- **Who:** `ManageLocations`. A site administrator sees and creates only links of the own sites.
  **API:** `GET` and `POST /orgs/{orgId}/guest-links`, `GET .../services`, `POST .../{id}/revoke`, `GET .../locations/tree`.
- **List:** place, state, services, end of validity, number of requests, 25 rows on each page. The page does not stand in
  the address.
- **Create a link:** site and at least one service (required), a place in the site, until it is withdrawn or 1 to 365 days.
  Only published services that are open to everybody and in no sensitive category are offered. Another site clears place
  and services.
- The link and its QR code are shown once, because the server keeps only a hash of the code.
- Withdrawing asks first. Requests that were already sent go on, and their guests still see the state.
- **Refused:** a link that somebody else has withdrawn, a changed version, an inactive place.
- **Tests:** `guestLinks.test.tsx`, `guest.spec.ts`, `screens.spec.ts`, `GuestLinkTests`.

## `/guest/requests/new` Request of a guest

- **Who:** everybody who holds the link. No account, and no name, address or phone number is asked for.
  **API:** `POST /guest/requests/preview`, `POST /guest/requests/photos`, `POST /guest/requests`.
- **Steps:** choose a service of the link, fill in its form, check, send. Five photos at most beside the form.
- The language is chosen on the page. What was typed stays.
- **No answer:** the same request is sent again with the same key and makes one work order only. Until then nothing can be
  changed, because the first try may have arrived.
- **A newer form:** answers that still fit stay, the others are named. A service that is gone leads back to the choice.
- **End:** the address of the state is shown once. Nobody can send it to the guest later.
- The code stands behind the `#`. **Refused:** a withdrawn, expired or unknown link with one and the same answer; too many
  requests of one link, organization or network address.
- **Tests:** `guestRequest.test.tsx`, `guest.spec.ts`, `screens.spec.ts`, `GuestRequestTests`, `GuestRequestPhotoTests`.

## `/guest/requests/status` State of a guest request

- **Who:** everybody who holds the address from the end of the request. **API:** `POST /guest/requests/status`.
- Shows the state, the service, the own words and the time in the zone of the browser. No number, no person, no reason of a
  refusal: approvers are told that a guest does not read their texts.
- The key stands behind the `#`. The number of the work order opens nothing.
- **Refused:** an unknown key. **Tests:** `guestRequest.test.tsx`, `guest.spec.ts`, `screens.spec.ts`, `GuestRequestTests`.

## `/guest/results` Result of an inspection for a recipient

- **Who:** everybody who holds the address of a link from the result page. **API:** `POST /guest/results/open` and `/print`.
- Shows the same three values, gaps, findings and answers as `/inspections/:id/result`, in the zone of the site. No internal
  instruction and no picture stands on the page: the PDF has the pictures and the signatures, in a language that is chosen.
- The code stands behind the `#`, so no address of a request holds it. The page is read once, because every reading is recorded.
- **Refused:** an unknown, ended or withdrawn link, always with the same sentence. An address without its code asks nothing.
- **Tests:** `results.test.tsx`, `results.spec.ts`, `screens.spec.ts`, `ResultLinkTests`.

## `/join` and `/join/request` Ask to join

- **Who:** everybody who holds the link. **API:** `POST /join/preview`, `POST /join/account`, `POST /join/request`.
- **`/join`** is what the link and the QR code open. It names the organization and the site, nothing else. A guest gives
  an address and gets a mail. The answer is the same for every address. A signed-in person asks at once.
- **`/join/request`** is what the mail opens. A new person gives name and password, a known one only confirms.
- **Phone number** on `/join/request`: may stay empty, and is there only when the installation sends text messages. It
  counts only with the code that was sent to it. **API:** `POST /join/phone-code`.
- The code gives no access. An administrator has to approve first.
- Both codes stand behind the `#`, like the code of an invitation.
- **Refused:** a used, expired, withdrawn or unknown code with one and the same answer; a second open request; a member.
- **Tests:** `join.test.tsx`, `join.spec.ts`, `screens.spec.ts`, `JoinTests`.

## `/portal/requests` My requests, `/portal/requests/:id` One request

- **Who:** everyone with `CreateRequests`. A person sees only the own requests, and gets "not found" for all others.
- **Shows:** number, place, state, the message of the decision and the photos. It never shows the internal note.
- **Photos:** JPEG, PNG and WebP, at most ten, as long as nobody has decided.
- **Withdraw:** asks first, and is refused after a decision. The page then loads the current state.
- **Tests:** `requests.test.tsx`, `requests.spec.ts`, `screens.spec.ts`, `RequestTests`.

## `/portal/requests/new` New request

- **Addresses:** `/portal/requests/new?asset=<id>` takes the asset and its place from a label or from the asset page.
  `/portal/requests/new?location=<id>` takes the place the same way, and the request then has no asset. An inactive place, or
  one the person may not use, is named as closed, and the form stays open for another place.
- **Fields:** place or asset, category, subject and description. All are required. Photos follow on the next page.
- **Field rules:** the form shows what the type for requests asks for: a confirmation, the place, or who may create the work.
  The place is measured only when the person presses the button. The server checks everything when the form is sent.
- **Recording:** both forms take a recording of the microphone or a sound file. It leaves the computer when the person asks for
  the words, or when the request is sent. The words of the machine come after what was typed, and the page says that a machine
  wrote them. Sending the request confirms them. A machine that is off, that failed or that may not hear the subject is named,
  and the request goes on with typed text.
- **Unsaved:** leaving a filled form asks first.
- **Tests:** `requests.test.tsx`, `recording.test.tsx`, `requests.spec.ts`, `assistance.spec.ts`, `screens.spec.ts`, `RequestTests`, `FieldRulePlaceTests`.
- **Catalog:** as soon as a service is open to the person, the page asks for the place, then for a service by category or
  search, then for its form, and shows a summary before sending. "None of these fits" leads to the simple form.
- **Form:** hidden fields are not sent. A photo of the form is sent once, and the request once, however often it is tried.
- **Changed form:** a new version is explained. The entries that still fit are kept, and the lost ones are named.
- **Unsaved:** leaving a filled form asks first, and so does choosing another service. Another organization starts again.
- **Tests:** `requests.test.tsx`, `catalogRequest.test.tsx`, `answers.test.ts`, `requests.spec.ts`, `catalog.spec.ts`,
  `screens.spec.ts`, `RequestTests`, `RequestCatalogTests`.

## `/operations/approvals` Approvals

- **Who:** the navigation shows it with `ManageWorkOrders`. The list has only requests of the sites of the person.
- **Filters:** those that wait for the person, search, site, category, department and age stand in the address. The oldest
  request comes first. Each row says for whom the request waits, and whether that person is late.
- **Approval steps:** when a rule names approvers, each of them approves, rejects with a reason or passes the step on with a
  reason. Anybody else with the right can only pass it on, also for an approver who has left. The new approver comes from the
  people who may decide on the request. The dialog shows what the earlier approvers said. The last decision comes after all steps.
- **Decision:** the dialog shows the request, its photos and unfinished work about the same thing. Approving sets priority,
  type, and a person, a team or a department. Rejecting needs a reason, which the person who asked can read.
- **Person:** the field shows only with `ViewMembers`. Without it, work goes to a team, a department or to nobody yet.
- **Refused:** a person who is no technician of the site, a team of another site, and a decision that came too late. The
  list then loads again.
- **Tests:** `approvals.test.tsx`, `approvalSteps.test.tsx`, `requests.spec.ts`, `screens.spec.ts`, `ApprovalTests`.

## `/inspections` Inspections

- Lists the inspections that the person may see, newest first. The filters stand in the address: "Mine", the status
  (open, late, handed in, cancelled), the site and the page.
- Each line shows the procedure, the status, the place or asset, the person, the due time and the result.
- "New inspection" is offered to people who plan work, and to technicians for themselves.
- **Tests:** `inspections.test.tsx`, `screens.spec.ts`.

## `/inspections/new` New inspection

- Starts an inspection that belongs to no work order: site, place or asset, procedure, person and due time.
- An inspection for oneself starts at once. Another person starts it on its page.
- A technician who does not plan work at the site is not asked for a person: they fill it in themselves. They find the
  published procedures here without the library.
- The same key goes with a repeated attempt, so a lost answer creates no second inspection.

## `/inspections/:id` One inspection

- Shows status, work order, place, asset, person, due time, and the times of start and end in the time zone of the site.
- The technician fills it in, on a phone in one column. Each answer is saved by itself with its version, and each question
  says "Saving", "Saved" or why it was not saved. While something is not saved, a notice stays and leaving the page asks.
- Unsaved answers wait in the memory of the open page, also when the person signs in again. They are sent again when the
  network returns. Closing the browser loses them.
- When two people changed one answer, both answers are shown and the person chooses.
- A question takes files with a note. A photo can get marks: the marked picture is a second file, and the original stays.
  The marks stand beside the marked picture in words, so nobody has to see the picture to know them.
- The position is read only after a press on the button. Without it the question can be answered with a reason.
- A signature is drawn or typed and has a role and a declaration. The page says when a name was typed, and says that this
  is not a qualified signature. When an answer changes, the signature is shown as no longer valid.
- Before handing in, the page lists what is missing, and each entry leads to its question.
- A step can ask that its document or video is looked at. Whoever hands in confirms it for themselves, also when somebody else
  has done so before. The page says that the confirmation proves no qualification, and shows who confirmed it and when.
- For a value outside the expected range the person can give the serial number of the piece and say that it needs a service.
  Both go into the finding and the work that follows. Nothing is ordered, and a number that does not belong here is refused.
- A finished inspection shows passed or failed, points, failed items and critical failures, and is only for reading.
- Whoever manages work can cancel an open inspection with a reason.
- "Download the PDF" gives the inspection as it is now, with its photos and signatures, in the chosen language.
- An inspection of a round has a link back to the round.
- A finished inspection shows its findings and its maintenance records, when there are any that the person may see.
- Whoever manages work can look for possible explanations, when the organization has turned them on. The accepted notes stand on the
  page for everybody who can open it, also after explanations were turned off. Without a note there is no such part.
- **Tests:** `answerQueue.test.ts`, `fillInspection.test.tsx`, `evidenceOfInspection.test.tsx`, `handIn.test.tsx`,
  `printInspection.test.tsx`, `newInsight.test.tsx`, `insightNotes.test.tsx`, `inspections.spec.ts`, `screens.spec.ts`.

## `/inspections/:id/result` Result of an inspection

- **Who:** everybody who may open the inspection. The way there stands on `/inspections/:id` once the form is handed in.
- **Three values that stand apart:** how many of the questions that apply have an answer, the conformity score, and whether a
  critical item failed. A full form never hides a critical failure.
- **Gaps:** every question without an answer with its reason, also the optional ones, and the questions that do not apply with the
  reason of the person. An entry leads to its question.
- **Also here:** work, place, asset, responsible people, times, duration, what was done, findings with their corrections and
  corrective work, the answers with files and signatures, and the PDF.
- **Links for recipients:** with `ManageWorkOrders` at the site. Name, email address and 1 to 90 days. The address is shown once,
  and the application sends no message. The list shows every opening, and a link can be withdrawn at any time.
- A notice says that the page decides nothing about the safety of a product. Nothing here speaks of another system.
- **Tests:** `results.test.tsx`, `results.spec.ts`, `screens.spec.ts`, `InspectionResultPageTests`, `ResultLinkTests`.

## `/quality-holds` Held batches, `/quality-holds/:id` One held batch

- **Who:** the navigation shows it with `ViewWorkOrders`. The server decides which batches a person sees.
- **List:** the batches that wait, the oldest first. The state and the site stand in the address (`status`, `site`).
- **One batch:** product, batch, site, the result of the inspection, the findings, and the work that sets the batch apart.
- **Isolation:** a person confirms the place. The end of the work confirms nothing and releases nothing.
- **Decision:** needs `DecideQualityHolds` at the site and a reason, and it is final. Nothing is chosen at first, and a release
  waits until the isolation is confirmed. A batch can be rejected before that.
- A notice says that the application does not decide that a product is safe, and the list says that it blocks nothing elsewhere.
- **Tests:** `quality.test.tsx`, `results.spec.ts`, `screens.spec.ts`, `QualityHoldTests`.

## `/inspection-rounds` Inspection rounds

- Lists the rounds that the person may see, newest first, with state, begin, due time, settled checkpoints and result. The
  filters stand in the address: "With my checkpoints", the state, the site, the program and the page.
- **Tests:** `rounds.test.tsx`, `problems.test.tsx`, `screens.spec.ts`.

## `/inspection-rounds/:id` One round

- Made for a phone first: the next checkpoint stands on top, with its place, asset, procedure and hint. Only that one can
  begin, because the checkpoints have an order. Whoever is not named there reads whom the round waits for.
- "Begin the inspection here" makes the inspection of the checkpoint and opens it. After it is handed in, the next one comes.
- "Go on without an inspection" asks for a kind and a reason. "Not applicable" does not count in the score, "Left out" counts
  with no points.
- Below stand all checkpoints with their result, then the state, the times and the score. Without a counted checkpoint the
  page says that there is no score.
- A missed round cannot begin any more, and the page says how to start a new one.
- **Tests:** `rounds.test.tsx`, `inspections.spec.ts`, `problems.test.tsx`, `screens.spec.ts`.

## `/inspection-programs` Inspection programs, `/inspection-programs/:id` One program

- The list shows how often the rounds of a program come, how many checkpoints they have and when the next one comes.
- The page shows the checkpoints in their order and the terms, with links to the rounds and the weekly history. People who
  plan work at the site can change it. Whoever may start a round can start one by hand.
- **Tests:** `programs.test.tsx`, `problems.test.tsx`, `screens.spec.ts`.

## `/inspection-programs/new` New program, `/inspection-programs/:id/edit` Change a program

- Site, name, team, checkpoints, dates and the time in which a round has to begin. The site stays after the first save.
- A checkpoint has a place or an asset, a procedure, a person and a hint. The list is ordered with a handle, by dragging or
  with the keyboard. What the server refuses at a checkpoint stands at that checkpoint.
- A round that exists keeps the checkpoints that it was made with.
- **Tests:** `programs.test.tsx`, `problems.test.tsx`, `screens.spec.ts`.

## `/checks` Checks

- One list at a time: controls, certificates, measurements, and the last controls of finished work. The list, the site and the
  filters stand in the address. Another list keeps only the site. Every list says that a record is no guarantee that a law or a
  standard is met.
- **Controls:** the kind, the asset, the state, the day and who inspects. "Only my controls" shows those of the reader.
- **Certificates:** the end of the newest version. A filter shows those that end within 60 days or have ended.
- **Measurements:** every digit of the value, what was expected and the word of the server. A value outside the tolerance leads
  to its finding.
- **Last controls:** only for people who plan work. They give one to somebody who had no part in the work.
- **Who:** `ViewAssets` reads, `ManageAssets` adds a control or a certificate, `ViewWorkOrders` records a measurement.
- **Tests:** `controls.test.tsx`, `controls.spec.ts`, `problems.test.tsx`, `screens.spec.ts`.

## `/checks/controls/:id` One control

- The interval, the next day, the inspector and every record, the newest first. A record cannot be changed. Only a control that
  passed moves the day on. The inspector is one member or an outside body.
- The inspector and people with `ManageAssets` record a control. Only the latter change it or take it out of use.
- **Tests:** `controls.test.tsx`, `controls.spec.ts`, `problems.test.tsx`, `screens.spec.ts`.

## `/checks/certificates/:id` One certificate

- Every version with its number, issuer, days and document. A renewal adds a version, and the earlier ones stay. A version takes
  one document, which cannot be replaced.
- **Tests:** `controls.test.tsx`, `problems.test.tsx`, `screens.spec.ts`.

## `/reports/inspections` Weekly inspections

- One line for each week and each site, team or program: planned, done, late, missed, with a failure, and the average score.
  The bar beside a score is only for the eye, the table says the same in numbers.
- Counts whole rounds or single inspections. Without a choice it shows this week and the seven before it. All filters stand in
  the address.
- **Tests:** `history.test.tsx`, `problems.test.tsx`, `screens.spec.ts`.

## `/findings` Findings, `/findings/:id` One finding

- **Who:** the navigation shows it with `ViewWorkOrders`. The server decides which findings a person sees, also an auditor.
- **Queues:** one at a time, in the address (`queue`): open findings, corrections that are overdue, corrections that wait for
  verification, findings closed in time, closed findings, forms without a signature, forms without a proof.
- **Filters:** site and program for every queue. Severity and "only my corrections" for findings, because a form has neither.
- **One finding:** state, severity, responsible person, due time in the time zone of the site, the work in which it was found
  and the corrective work. Work that the person may not open shows only its number, its state and its team. The page links
  to the inspection when the person may see it. When open work for the place belongs to an earlier finding, the page says
  so, and this one is corrected and verified by hand.
  When the inspection gave a serial number or the need for a service, both stand here. The page says that nothing was ordered.
- **Measurement:** a finding that comes from a measurement outside of its limits shows the first value, the limits and the
  last value, in words and never by colour alone. A later value within the limits is noted and closes nothing (ADR-0058).
- **Sensitive work:** its findings show only to the teams of its category, to the responsible person and to whoever has the
  corrective work. An administrator outside the teams does not see them either.
- **Buttons:** each one shows only when the server allows it. Assigning asks for a person, a due time and a severity; the
  severity of a critical question stays. Corrective work is created once, also after a lost answer.
- **Second person:** whoever had a part in the correction, or measured the value, cannot verify it, and the page says so. A decision is chosen by
  hand and always needs a reason.
- **Corrections:** all of them stay on the page, each with the decisions about it.
- **Forms:** each one has a link to its inspection.
- **Tests:** `findings.test.tsx`, `findings.spec.ts`, `screens.spec.ts`, `FindingVerificationTests`, `FindingQueueTests`,
  `FindingProgramTests`, `SensitiveFindingTests`, `MeasurementFindingTests`.

## `/work-orders` Work orders, `/work-orders/:id` One work order

- **Who:** the navigation shows it with `ViewWorkOrders`. Planners see the work of their sites, others the work they are part of.
- **Filters:** search, whose work, state, priority, site, team, and the first and last due day stand in the address
  (`dueFrom`, `dueUntil`). The days count in the time zone of the person. The team filter shows only with `ViewTeams`.
- **More filters:** stage, source, work type, category, department, asset and person. Their lists are read only when the part
  is opened, and only with the right to see them.
- **Week:** seven days with what is due and what was completed. Each number opens its records. It counts for whose work, site,
  team, person, department, asset, category and type. The first day follows the profile. The week stands in the address (`week`).
- **Saved filters:** up to 50 for each person, under a name of its own. They can be opened, changed, renamed and deleted, and only
  their owner sees them. The first and last due day are not kept, because the server keeps the days of a figure only.
- **Board:** `view=board` shows new, read, started and completed work in columns, with the same filters. A card names priority,
  place, responsible person, person who entered it, estimate and the time left or late, all in words. "Move" opens the steps
  that the server allows for this work, the same ones as on its page, for mouse and keyboard alike. A card can also be dragged to another column. That opens the same
  steps and changes nothing by itself.
  Work that waits for approval, was rejected or was cancelled has no column. A column shows the first 25 and leads to the rest.
- **Coming from a figure:** a link of the dashboard also brings the figure (`measure`), the work type (`type`) and the period
  (`today`, or `from` and `to`, in the time zone of the site). The page names each of them, and each one can be removed.
- **Left out:** a request that waits for a decision. It stands under Approvals.
- **Due date:** list and page show it in the time zone of the site.
- **Progress:** the page shows the four stages of the board as a line of steps. Work without a stage has none.
- **Blocked:** a missing work permit and a request for support that waits stand above everything else, until the work is over. A button
  leads to that part of the page.
- **Page:** state, planning, the work, photos and history. Changing and cancelling show only when the server allows them.
- **Cancelling:** needs a reason, which stays on the page.
- **Assigning:** a planner chooses a person, a team or a department. Only active technicians of the site are offered. A new
  person starts from the beginning. The history names the person before and after.
- **Taking work:** a technician takes open work out of a queue. Whoever comes second learns that it is gone.
- **Several records:** a planner chooses rows of the page and assigns or cancels them together. Each record is checked and
  saved by itself. Refused ones stay chosen, with the reason beside their name. Assigning needs work of one site.
- **Review:** who may review closes finished work, returns it or opens closed work again. Returning and reopening need a
  reason. The page shows recorded time, files, summary, service target and what the category asks for.
- **Recorded time:** activity, person, start, end and minutes. Whoever may read the hourly rates also sees the amount, the rate and
  the day from which it counts. Without that right there is no such column.
- **Outside service:** with `ManageCosts` and `ViewVendors` in the site and a job of a vendor on the work, the costs offer to add its
  hours at the agreed price, or its invoice. A job is counted once: the second time the page shows `cost.already_counted`.
- **Former technician:** the page says so when the person can no longer do work at the site.
- **Approval steps:** a request with approvers shows each step with its times, its reason and who passed it on. Nobody is
  offered a start before the last decision. The person who asked only sees that the request waits.
- **Comments:** whoever sees the work reads and writes them, in every state, also on the page of the technician. A comment can
  mention up to 20 people who see the work. It cannot be changed or removed. When the answer to a comment is missing, the page
  keeps it and sends it again as the same request.
- **Promised times:** first response and closing with their targets, the pause and the end of the clock, and what came late.
- **Escalations:** every level that was reached, and who escalated by hand, with the reason. The button shows only when the
  server allows it. A reason is required. Planners and administrators of the site are told.
- **PDF:** whoever sees the work can download it. Sending it by mail shows with `ManageWorkOrders` at the site, to 1 to 10
  people who see the work. The page says that the mail is on its way, not that it has arrived.
- **Repetition:** the rule, the next work, and links to the first and the latest work. With `ManageWorkOrders` at the site it is
  set, changed and stopped. A rule goes by calendar, with a time at the site, or by the closing of the last work. Work that
  waits for a decision, was rejected or cancelled gets no rule. After a lost connection the page finds out whether a change
  has arrived.
- **Procedure:** whoever sees the work reads the bound version with all its questions, also without the right to the library.
  A planner chooses, changes or removes it until the work starts. Otherwise the page says why: the request waits for a
  decision, the work has started, or it is over.
- **Applying a template:** first the page compares the work with the template: what is filled, what is replaced, and which
  version of the procedure comes. Only then the planner confirms. When work, template or procedure changed since, nothing is
  applied. The comparison is read again and marks what is new. After a lost answer the page says whether the first try has
  arrived, and then offers no second one.
- **Follow-up work:** a planner sees the work that the template suggests after some answers, each with a link to the form. The
  link brings the template and the asset or the place. The new work has no link back.
- **Work of other teams:** the work that has to be finished first or can wait, with its state, team, due time, diagnosis and
  reason, and the work that needs this one. A technician of the work chooses a team, a planner also a person. A planner can
  link existing work. A circle is refused.
- **Findings:** what was found during the work, also each measurement outside of its limits. Whoever does the work or plans
  it reports a finding.
- **Maintenance records:** one PDF for each approved closing of maintenance work, the newest first. Earlier ones stay. The
  page calls it an internal record. When a record holds forms or findings that the person may not see, the page gives this
  reason instead of the download. A planner asks again for a record that could not be made.
- **Last control:** its state, the finding of a failed control, what was done, what prevents it, and the control after the
  correction stand together. The result is only read here.
- **Field rules:** the page shows what each stage still asks for and what was recorded. A planner who does not do the work can
  accept or refuse an uncertain place and release one condition, each with a reason. Nobody decides about work of their own.
- **Support and handover:** whoever has the work asks for help or for somebody else, and says what was tried and which skill is needed. The
  request changes nothing about the work. A planner refuses with a note, or approves. Only an approved handover gives the work to the chosen
  person: the running time ends, what was done stays, and the earlier person loses the access that came from the assignment. The next person serves
  the place, does this type of work, has its skills and is there when the work is due. The history of the requests stays (ADR-0064).
- **Materials:** what the template or an earlier work has given: parts with their spare quantity, an expected cost, a document and
  the usual vendor. One sentence says whether all parts are there, and whether the work may start without them. Without `ViewStock`
  the page says that the stock is hidden, not that nothing is missing. The expected cost is named an estimate. Follow-up work
  shows its reason, the serial number and the work that it comes from. A missing part leads to a purchase request that is
  filled in, and nothing is sent by itself (ADR-0072).
- **Parts:** needed, reserved, used and available are separate numbers. Whoever plans the work sets the need, reserves from a
  bin of the site and releases. Handing out and taking back need `IssueStock`.
- **Costs:** with `ViewStockCosts` in the site, time, parts and extra costs stand as lines of their own, with the sums of the server. Labour
  that the reader may not see is named as left out. Links lead to every cost of the work and to its ledger lines.
- **Ledger:** `ManageCosts` in the site sends the costs to the ledger of an outside system. The person chooses the connection. Afterwards the
  page says how many lines are new, how many other costs stay here, and whether labour is missing because the person may not read its rate.
- **Recording:** work that began with a recording lets people hear it, and shows the confirmed words apart from those of the
  machine.
- **Tests:** `workCosts.test.tsx`, `sendToLedger.test.tsx`, `ledger.spec.ts`, `conditions.test.tsx`, `support.test.tsx`, `SupportRequestTests`, `workOrders.test.tsx`, `board.test.tsx`, `week.test.ts`, `weekStrip.test.tsx`, `savedFilters.test.tsx`, `comments.test.tsx`, `dependents.test.tsx`, `compliance.test.tsx`, `connections.test.tsx`, `workPage.test.tsx`, `repetition.test.tsx`, `workProcedure.test.tsx`,
  `workOrders.spec.ts`, `workPage.spec.ts`, `workProcedure.spec.ts`, `screens.spec.ts`, `WorkOrderTests`, `AssignmentTests`, `BulkTests`,
  `workParts.test.tsx`, `workMaterials.test.tsx`, `parts.spec.ts`, `materials.spec.ts`, `WorkPartTests`.

- Work with a procedure shows its inspections with their result. Its technician starts one while the work is in progress.
  Whoever manages work is told when the work was handed in without a completed inspection.

## `/work-permits` Work permits, `/work-permits/:id` One work permit

- **Who:** whoever sees the work sees its permits. `RequestWorkPermits` asks for one, `ApproveWorkPermits` reviews, approves,
  refuses and closes, `StartWorkPermits` starts and hands back.
- **Shows:** type, work, place, status and period on the clocks of the site. One permit shows its terms, its crew, what is
  missing, and what happened, with the signatures.
- **Filters:** number or title of the work, status, type and site. They stay in the address.
- **Next step:** only the steps that the server allows this person. Whoever has a part in the work reads that somebody else has
  to go on.
- **Without a connection:** every step is locked, a note says why, and nothing is kept to be sent later.
- **Period:** a date or time that cannot be read is refused and nothing is saved.
- **Tests:** `permits.test.tsx`, `work-permits.spec.ts`, `screens.spec.ts`, `WorkPermitTests`, `WorkPermitVisibilityTests`.

## `/environment/obligations` Environmental obligations, `/environment/obligations/:id` One obligation, `/environment/obligations/new` New obligation, `/environment/obligations/:id/edit` Change an obligation

- **Who:** whoever can see the work of the site sees its obligations.
- **Shows:** what a site has to record for waste, water, air and noise, who is responsible, and how many records are missing or
  outside the limit. One obligation shows its limits with their approval, its documents, the result of each period
  and its breaches. Each breach leads to its one case in the findings, or says that the case is open to other persons only.
- **Evidence:** whoever manages the work of a site downloads a table for a range of days. The list asks for the site, the page of an
  obligation keeps its own.
- **Filters:** area, site, and only with missing records. One obligation filters its periods by result. They stay in the address.
- **Does:** with the right to manage work at the site: a new obligation, a change of its name, source, owner and last day, a new limit, a
  document, its renewal and its one file. Whoever may record opens the form of a period and hands it in on the page of the inspection.
- **Limits:** another person with the right `ApproveEnvironmentLimits` approves or refuses a limit, the refusal with a reason.
- **Errors:** when the form of the obligation has changed, or somebody else was faster, the page says so and offers the current version.
- **Wording:** a limit is one of the organization. No text says that a value is allowed by law, and a period without a record or
  without an approved limit is never shown as within the limit (ADR-0071).
- **Tests:** `environment.test.tsx`, `obligationSteps.test.tsx`, `evidence.test.tsx`, `environment.spec.ts`, `screens.spec.ts`.

## `/admin/work-permit-types` Types of work permits, `/admin/work-permit-types/:id` One type

- **Who:** `ManageCategories` for the whole organization.
- **Shows:** the three given types and the ones of the organization, with the published version. One type shows the next
  version, the kinds of work and categories that need it, and its published versions.
- **Write and publish:** one line is one point. The next version counts for nobody before it is published, and a published one
  never changes. Publishing asks first.
- **Tests:** `permitTypes.test.tsx`, `work-permits.spec.ts`, `screens.spec.ts`, `WorkPermitTypeTests`.

## `/work-orders/new` New work order, `/work-orders/:id/edit` Change

- **Addresses:** `/work-orders/new?asset=<id>` takes the asset and its site. The page of an active asset has a button for it.
  `?template=<id>` starts with a template.
  `/work-orders/new?location=<id>` takes the place and its site, and the page of an active location has a button for it. An
  inactive place, or one where the person plans no work, is named as closed, and the form stays open.
- **Procedure:** the one of the template, or a chosen one when the template has none. The work gets the version that is shown.
- **Fields:** site, subject, description and type are required. A request that became work also keeps a category.
- **Place:** a chosen asset gives its own place. Another site clears place, asset and target.
- **Due date:** entered with the clock of the site. The estimate is 1 to 10,080 minutes, checked by the server.
- **Reminder:** a time at the site. The assignee is told then. The planners are told when nobody has the work or the
  assignee may not see it any more, and without a planner everybody who may manage work at the site. Finished work reminds
  nobody.
- **Fixed:** the site of an existing work order. Who does the work is not part of this form.
- **Conflict:** if somebody else has changed the work, the page offers the current version.
- **Field rules:** a chosen type shows its conditions for new work, as in the form for a request. Changing work asks for none.
- **Unsaved:** leaving a filled form asks first.
- **Tests:** as above.

## `/dashboard` Dashboard

- **Who:** everybody who is signed in. The server decides which figures and short cuts a person gets. Without any figure the
  page shows only the short cuts.
- **Short cuts:** inviting needs `ManageMembers`, new work `ManageWorkOrders`, and a request `CreateRequests`.
  The chosen site goes along to every page that has a filter for it.
- **Filters:** period and site stand in the address. Without a period the page is about today.
- **Figures:** each one opens the work orders with the same figure, site and period. What this person may not know at
  the chosen site is left out, not shown as zero. An average of nothing is said in words.
- **Now:** critical assets do not follow the period, only the site.
- **The day of the person:** open work of each of the groups, with high and very high priority, and the requests to decide. The
  groups overlap, so the page adds nothing up. Each figure opens exactly its records (ADR-0054).
- **By stage:** today and all time stand side by side, and chosen days get a third column. Departments follow the period. Types
  show what nobody has begun, and what was completed in the last seven days. The days are those of each site, also
  in the list that the figure opens (`measure=CompletedLastSevenDays`).
- **Repair time and target:** the target comes from the service policies of the same work. Without data the page says so and
  calls it neither reached nor missed.
- **Warnings of critical assets:** "It stands", "Open fault" or "No warning", with the last fault.
- **By department:** a card for each department whose queue holds work of the period, with its states in words, and one for work without
  a department. The team stands in the address (`team`). A card opens the list with the same days, site and team. The cards, the list and the
  board of `/workforce` count with one query, so the numbers agree (ADR-0064).
- **Pictures:** the bars of the open work by type stand in a table under their numbers, so nothing is only a picture.
- **Period changed:** old figures are not shown under a new period.
- **Tests:** `dashboard.test.tsx`, `period.test.ts`, `reports.spec.ts`, `screens.spec.ts`.

## `/dashboards` List of the dashboards

- **Who:** the navigation shows it with `ViewReports`. It holds the own dashboards and those that others share by a right.
- **Content:** name, who may read it and the number of cards.
- **Tests:** `dashboards.test.tsx`, `screens.spec.ts`.

## `/dashboards/:id` One dashboard

- **Who:** its owner, and everyone with the right that it is shared by. Each reader gets the figures of their own rights.
- **Address:** `from`, `to` and `site`. They replace the same filters of the cards. Days reach only the cards that take days.
- **Cards:** a number, a table, a ring, columns or a line, with the target and the period before. Columns of places, teams,
  assets and kinds lie on their side, so that their names have room. Below each drawing the same numbers open as a table.
- **Link:** the name of a card opens its report with the filter that the card used.
- **Again:** a card with an interval reads again only while the page is visible.
- **Lost right:** the figures leave the card and the memory of the browser, and a sentence takes their place.
- **Tests:** `dashboards.test.tsx`, `screens.spec.ts`.

## `/dashboards/new` New dashboard

- **Who:** everyone with `ViewReports`. It belongs to the person who makes it, and one person keeps at most 20.
- **Content:** the name, the right that shares it, and up to 24 cards. The editor is the same as for a change.
- **Tests:** `editor.test.tsx`, `dashboard-editor.spec.ts`, `screens.spec.ts`.

## `/dashboards/:id/edit` Changing a dashboard

- **Who:** only its owner. Others read a sentence instead of the editor.
- **Cards:** a dialog offers only the shapes, groups, days and filters that the chosen report has. The cards show their
  figures at once. The comparison with the period before appears after saving, because only a saved card has it.
- **Order and width:** by pulling a card or its edge, and with the buttons "Move earlier", "Move later", "Narrower" and
  "Wider". A screen reader hears the new place or width, and the focus stays on the button.
- **Conflict:** when another tab saved first, every entry stays. The person decides to go on, and saving then replaces the
  newer version.
- **Tests:** `editor.test.tsx`, `draft.test.ts`, `dashboard-editor.spec.ts`, `screens.spec.ts`.

## `/reports` Catalogue of the reports

- **Who:** the navigation shows it with `ViewReports`.
- **Content:** every report in its group, with the name and the description in the language of the person. A report without
  the rights for its records, or without kept records, has no link and says why.
- **Search:** looks at names and descriptions and stands in the address.
- **Reports with their own page:** the older report pages, each for those who may open it.
- **Tests:** `catalogue.test.tsx`, `screens.spec.ts`.

## `/reports/:reportId` One report of the catalogue

- **Who:** `ViewReports`. A report that is closed for the person shows the reason and asks nothing.
- **Address:** `from`, `to`, `site`, `team`, `asset`, `dimension` and `page`. Only filters that the report offers are shown and sent.
- **Content:** the totals, one for each unit, with what they were made of. Groups as a drawing and as a table with the same
  numbers. The records behind them in pages, each with a link where it has a page.
- **No data:** a share or an average without anything to hold it against reads "No data", never 0. Missing labour costs and
  records without a value are said above the figures.
- **Files:** CSV, Excel and PDF with the same filter, in the language of the person.
- **Explanations:** when the organization has turned them on, a link takes the filter to the preview. The accepted notes at a report
  are only those of the person, each with its own days.
- **Tests:** `result.test.tsx`, `newInsight.test.tsx`, `insightNotes.test.tsx`, `catalogue-reports.spec.ts`, `screens.spec.ts`.

## `/reports/operations` Operation reports

- **Who:** the navigation shows it with `ViewReports`.
- **Content:** the eleven operation views with their name, the question that each one answers, and the reports of the
  catalogue that it stands on. A view without the rights for its records, or without kept records, has no link and says why.
- **Tests:** `operationViews.test.tsx`, `operationViews.spec.ts`, `screens.spec.ts`.

## `/reports/operations/:viewId` Operation report

- **Who:** with `ViewReports`. A view that cannot be opened says why.
- **Content:** the filter by first and last day with a time, site, state, team, department and kind of work. The hours are
  those of each site, and the time at the end no longer counts. The view of the waiting maintenance has no state of work.
  The totals of the whole selection stand above the rows. The view of the productivity compares site, department and team
  by kind of work, one figure at a time, as chart and as table from the same rows. What is missing is said with its
  reason, never as zero. The view of the performance keeps labour, elapsed time, waiting, planned time and service level
  time apart and explains the difference. It splits by person only for who may see persons, off at first and in the order
  of the names, without a ranking. A count leads to the works behind it. Amounts of several currencies stand beside each
  other. The times are those of the site, and what is left out about people is explained once.
- **Steps:** a row of a work has a menu with the steps that the server allows this reader: assign, give to somebody else
  with a reason, go on, postpone and cancel. They use the dialogs of the work itself. After a step the rows are read
  again with the same filter and page, and a work that no longer belongs leaves the list. When somebody else was first,
  the page says so and offers the current version. After a lost connection the same change can be sent again safely.
  Postponing asks only for the new date, because the server keeps no reason for it.
- **Ways:** cards on `/dashboard`, `/workforce`, `/reports/work-orders` and `/reports/:reportId` lead here with `ViewReports`
  and take their filter along. A button leads back to that page with its filter and page. Filters that this view does not
  take are named.
- **Address:** `from`, `fromTime`, `to`, `toTime`, `site`, `status`, `team`, `department`, `type`, `priority`, `person`,
  `shift`, `hour`, `measure`, `byPerson` and `page`, so a reload and a link open the same numbers. A time without its day is
  left out. `back` holds the page to go back to, and only pages of this list are taken. `without` holds the filters that did
  not come along.
- **Files:** the whole view as CSV or Excel file in a chosen language, with the filter of the page. More than 10,000
  records are refused with that reason.
- **Refusals:** a refused filter is named, and the field shows the reason where it stands. A period that is too long says
  so.
- **No data:** the page says that no work matches.
- **Tests:** `filter.test.tsx`, `table.test.tsx`, `pivot.test.tsx`, `times.test.tsx`, `file.test.tsx`,
  `interventions.test.tsx`, `steps.test.tsx`, `ways.test.tsx`, `operationViews.spec.ts`, `interventions.spec.ts`,
  `screens.spec.ts`.

## `/reports/operations/:viewId/works` The works behind a count of an operation report

- **Who:** as the report, from a count of a row or of the totals. A count that opens no list says so.
- **Content:** how many works there are, which is the number that was pressed, and the works by page, each with a link to
  the work. The times are those of the site. A person or a work time that is left out is named as left out.
- **Address:** the filter of the report with `figure`, `row` and `page`. The way back restores the filter and the page of
  the report, which stands in `viewPage`.
- **No data:** the page says that no work matches.
- **Tests:** `works.test.tsx`, `operationViews.spec.ts`, `screens.spec.ts`.

## `/reports/schedules` Planned reports

- **Who:** the navigation shows it with `ViewReports`. Each person sees the own plans, and the deliveries that they planned
  or get.
- **Address:** `tab=deliveries`, `schedule` for the deliveries of one plan, and `page`.
- **Plan:** report, site, team, asset, how often, day, time, format, recipients and the last day. The clock is the one of a
  chosen site, and its time zone stands beside it. The recipients are the people who can open the report at that site. Who
  lost the right stays named as such and can be taken out.
- **Language:** the first choice is the language of each recipient: the mail comes in their own language, and the file in the
  language in use at the download. A chosen language counts for the mail and the file of everybody, and the list names it.
- **States:** active, stopped, ended, and stopped because the person who planned it lost the right. That one tells what to
  do. Changing a plan that does not run starts it again, and the button says so.
- **Conflict:** the entries stay. The person decides to save them over the newer version.
- **Deliveries:** the days of the report, the recipient and the result in words, with the reason, the attempts and the end
  of the link. Who planned it can try a failed or refused one again and cancel one, also after the mail was sent.
- **Tests:** `schedules.test.tsx`, `screens.spec.ts`.

## `/reports/runs/:runId` The link in the mail of a planned report

- **Who:** everybody who is signed in. The server gives the file only to the recipient, with the rights of that moment.
- **Content:** what the link is for, and one button. The server is asked for nothing before the button is pressed, so
  the page says nothing about the report.
- **File:** in the language of the reader, with the name that the server gives.
- **Closed links:** an expired and a cancelled link read the same. A link of another person or organization, an unknown one
  and a lost right have a sentence each, without what the link held.
- **Tests:** `reportRun.test.tsx`, `report-run.spec.ts`, `screens.spec.ts`.

## `/reports/work-orders` Work order report

- **Who:** the navigation shows it with `ViewReports`. The report covers the sites in which the person has this right.
- **Filters:** period, site, team, work type, figure, state, priority and person stand in the address. The team filter shows
  only with `ViewTeams`. A person is chosen in the table "By person" and can be removed above. Requests that wait for a
  decision or were rejected never were work, so their states are no choice.
- **Content:** totals, work by team, work by person, and the work itself in pages. Without any target there is no share, and
  that is not zero percent. 100% means all, and 0% means nothing.
- **Figures:** open, overdue, completed and cancelled lead to the same report with that figure, in the groups also with the
  team or the person. Old figures are not shown under a new filter.
- **Files:** CSV and Excel hold all the work of the filters, not only the page, in the language of the interface.
  The day in the name follows the site, or the organization when no site is chosen.
- **Too large:** above the limit of the server nothing is saved, and the page asks for a shorter period or more filters.
- **Tests:** `report.test.tsx`, `reports.spec.ts`, `screens.spec.ts`.

## `/reports/critical-assets` Reliability of critical assets

- **Who:** the page of the critical assets leads here with `ViewReports`. The report covers the sites in which the person
  has this right.
- **Filters:** period and site stand in the address. Without a period the figures cover the last 30 days.
- **Content:** the figures of each critical asset in use side by side. What is unknown says so. The name leads to the
  downtimes of the asset.
- **Tests:** `reliability.test.tsx`, `screens.spec.ts`.

## `/activity` Recent activity

- **Who:** the profile menu shows it with `ViewWorkOrders` or `ViewAssets`. The list holds only what the person can see.
- **Filters:** period, site and person stand in the address. The filter for people shows only with `ViewMembers`.
- **Rows:** the record as a link, what happened, who did it, and when in the time zone of the site.
- **Tests:** `activity.test.tsx`, `reports.spec.ts`, `screens.spec.ts`.

## `/maintenance/plans` Maintenance plans

- **Shows:** title, asset, state, how often, who maintains and the next time, in the time zone of each plan. Search finds
  the title and the asset. The filters are the site and the state. All stand in the address.
- **Row:** a menu with the steps that the plan allows now, so nobody has to leave the list for them.
- **Who:** `ManageWorkOrders`, each person for their sites.
- **Tests:** `plans.test.tsx`, `maintenance.spec.ts`, `screens.spec.ts`.

## `/maintenance/plans/new` New maintenance plan, `/maintenance/plans/:id/edit` Change

- **Fields:** asset, subject, description, work type, category, priority, estimated time, person, team or department,
  first and last day, time at the site, length of the interval, months of the season, days that are left out, days before,
  procedure.
- **Procedure:** the picker offers the published procedures that are not archived. No procedure is possible too. The work of
  each period gets the newest published version. When the procedure was archived after somebody wrote the draft, saving is
  refused, and the message stands at the field until another one is chosen or the field is empty. A published plan may keep
  its archived procedure, and the form says so.
- **Preview:** the coming periods with the site, the place, start, end and the time when the work is made. It saves nothing.
  After a change the page says that the preview is old. It does not check the procedure.
- **Saving:** makes a draft. A published plan goes on unchanged until the draft is published. Other dates of a published plan
  need a reason.
- **Refused:** the entries stay, and the message stands beside its field.
- **Tests:** `plans.test.tsx`, `maintenance.spec.ts`, `screens.spec.ts`.

## `/maintenance/plans/:id` One maintenance plan

- **Shows:** the state, the terms, the waiting draft, the periods and all versions. The terms name the procedure with a link
  into the library. When the procedure of the published terms is archived, the page says that the work goes on with its last
  version.
- **Publish:** a plan that needs the same asset, person or team as another plan at the same time is not published. The page
  lists the conflicts and offers another date, with a reason. A plan of a site that the person does not plan for has no name
  in this list. When the draft names a procedure that was archived in the meantime, the page says that another one has to be
  chosen or none.
- **Suspend, resume:** suspending needs a reason and leaves open work open. Resuming checks the conflicts again.
- **Tests:** `plans.test.tsx`, `maintenance.spec.ts`, `screens.spec.ts`.

## `/maintenance/plans/:id/periods/:day` One period

- **Shows:** the state, the first target and the present one, the work order, and each change of the date with person and
  reason. The day in the address is the day by the plan, so it stays the same after a move.
- **Move:** needs a reason. The first target stays in the record, and the later periods do not move. A missed period
  can get a new date too. Work that is done or cancelled cannot move, and a suspended plan must go on first: the dialog says
  so and links to the plan.
- **Changed by somebody else:** the dialog starts from the present date. A move in the meantime is not overwritten.
- **Tests:** `plans.test.tsx`, `maintenance.spec.ts`, `screens.spec.ts`.

## `/maintenance/calendar` Maintenance calendar

- **Views:** week with a row for each asset, month, and list. All show the same periods, and the address keeps the view,
  the day and the filters.
- **States:** coming, late, suspended, missed, done, cancelled and moved are words, so nobody needs the color.
- **Numbers:** the periods by category and state. Each number opens the list of what it counts, such as the late ones.
- **Days:** in the list, a first day after the last one takes the last one along, and the reverse. Earlier, later and another
  view start from the days that the list shows. A chosen category stays in the choice, also when the days have none of it.
- **Move:** from the menu of a row in the list, or from the page of the period, also with the keyboard.
- **Limits:** a board shows at most 500 periods and asks for a filter above that. The list covers at most 366 days.
- **Who:** `ManageWorkOrders`.
- **Tests:** `calendar.test.tsx`, `days.test.ts`, `maintenance.spec.ts`, `screens.spec.ts`.

## `/meters` Meters

- **Shows:** name, asset, present value with its unit and the next reading, the late ones first. A late reading, a meter
  without a reading and one out of use are words.
- **Filters:** a text, the site, only late readings, and one asset. The tab "Maintenance" of an asset leads to its meters.
- **Who:** `ViewAssets`. The button for a new meter needs `ManageWorkOrders`.
- **Tests:** `meters.test.tsx`, `meters.spec.ts`, `series.test.tsx`, `energy.spec.ts`, `screens.spec.ts`.

## `/meters/new`, `/meters/:id/edit` Meter form

- **Asks for:** asset, name, kind and unit, the time between readings, the next reading, and the subject, type and team of the
  work that asks for a late reading. Asset, kind and unit stay as they are after the first save.
- **Who:** `ManageWorkOrders`.
- **Tests:** `meters.test.tsx`, `screens.spec.ts`.

## `/meters/:id` Meter

- **Shows:** the present value, the next reading, the open work that asks for one, the rules and the history.
- **Rules:** above, below, equal, or every amount of use. A rule by use shows the reading at the last maintenance, the next
  target and what is left until then, or by how much it is passed.
- **History:** a chart and a table of the same lines. A corrected value stays in the table with its correction, and is not in
  the chart. A reset begins a new line in the chart.
- **Reading:** fits a phone. The present time is filled in, and a late reading gets its own time. Read during a maintenance, it
  begins the next period of use. Sent again after a lost connection, it counts once.
- **Course:** only when a source sends to it. The use, the average, the lowest and the highest value for each hour or day, as a
  chart and a table of the same values. A gap is drawn as a gap and named, never as zero. The use inside gaps stands apart, and
  an estimated part is named.
- **Filters:** the period and the step of the course. They stand in the address, in the time zone of the site.
- **Who:** `ViewAssets` reads and enters readings. Correction, reset and rules need `ManageWorkOrders`.
- **Tests:** `meters.test.tsx`, `meters.spec.ts`, `screens.spec.ts`.

## `/work-schedule` Work schedule

- **Views:** a day as a timeline with its hours, a week with a row for each day, and a month. Day and week have a column for
  each person. The same work also stands by its state. The address keeps the view, the day and the filters, so nothing is lost
  between the columns of people and the columns of states.
- **Filters:** site, team, department and one person (`person`), or a search in the names. The type of work filters the open work.
- **Planned and worked:** a booking says "Planned". A time that somebody really worked says "Worked", has a card of another kind and
  cannot be moved. It stands on the day and at the hour at which it began. A pause ends it.
- **First day:** the week and the month begin on the first day of the profile.
- **Load:** each shift shows its booked minutes and what is left, or how much is too much. An absence and work that the person may
  not see also take time. An absence that an outside system sent says so. A shift that goes on after midnight stands on the day on which it starts.
- **Open work:** without a person, or with a person but without a time. When nobody fits, a warning says so and the reason
  stands beside the work.
- **Move:** by mouse, or from the menu of the work, also with the keyboard. Both open the same choice of person, time and length with the
  load of the present and the new shift, before and after. A move never changes the state of the work. A failed or cancelled move
  puts the work back, and the reason stands in the dialog. After the change of another person the current version can be loaded.
- **Hand over:** to another shift, with a reason, a note and, if wanted, another team. Earlier handovers stand below.
- **Take out:** the work goes back to the open work.
- **Proposals:** for chosen open work, each with person, time, skills and load, or the reason why nobody fits. Nothing changes
  before the person assigns, and each piece of work gets its own answer. Without the assignment help of the site there are none.
- **Limits:** a page shows 25 people. The status view shows the people of the same page.
- **Who:** `ManageWorkOrders`. The filters by team and department also need `ViewTeams`.
- **Tests:** `workSchedule.test.tsx`, `schedule.test.ts`, `workforce.spec.ts`, `screens.spec.ts`.

## `/costs` Costs

- **Who:** `ViewStockCosts` for the site. A line of a work also needs the right to open that work. `ManageCosts` adds and takes back.
- **List:** kind, day, work, asset, department and vendor, how the amount came about, and the amount. Work and asset are links for
  whoever may open them.
- **Sums:** one row for each currency, counted by the server over every page. Currencies are never added up.
- **Labour:** when a line of labour is left out because the person may not read its rate, the page says so. The column shows
  "Left out" or "Only a part of it", and the sum is called "Sum without all labour".
- **Not counted:** minutes without a rate and movements of parts without a price are named above the sums.
- **Filter:** site, kind, currency, department and days stand in the address, `asset` and `work` come from other pages. The filter
  counts for the lines, the sums and the file, so the file keeps to the chosen currency. Without one it holds all currencies.
- **Own cost:** only an outside service or another expense. Labour comes from the recorded time and parts from the stock.
- **Order:** what arrives on an order is already a cost. An own cost that names an order is refused with
  `cost.order_already_counted`. The field shows to whoever sees orders of the site.
- **Taking back:** needs a reason and adds a second line below zero. Nothing is deleted.
- **API:** `GET` and `POST /costs`, `GET /costs/summary`, `GET /costs/export`, `POST /costs/{id}/reverse`.
- **Tests:** `costs.test.tsx`, `costs.spec.ts`, `screens.spec.ts`, `CostTests`, `CostAccessTests`.

## `/costs/rates` Hourly rates

- **Who:** `ManageCosts`. The list holds the rates that the person may read. The rate of a person or a skill needs the right in the whole
  organization, and also `ViewMembers` or `ManageWorkOrders` to find them.
- **List:** whose rate it is, the price of one hour and the first day. The rate that counts today is marked. Old rates stay, because
  time was counted with them.
- **New rate:** counts from its first day until a later one begins. It cannot be withdrawn.
- **API:** `GET` and `POST /cost-rates`.
- **Tests:** `budgets.test.tsx`, `screens.spec.ts`, `CostTests`, `CostAccessTests`.

## `/ledger-lines` Ledger lines

- **Who:** `ViewStockCosts` for the site. A line of a work also needs the right to open that work, and a line of labour the right to
  its rate. Only `ManageCosts` in the site shows the button that sends a line again.
- **List:** kind, part, day, work, quantity with its unit, amount, cost centre and the answer of the ledger with its acceptance
  number. A correction names the number of the first line, or says that it waits for it.
- **Filter:** site and state stand in the address, `work` comes from a work order.
- **Problems:** closed period, unknown cost centre, refusal, no answer and a connection that ended. Each one says what to do next. After no
  answer the page says when the server tries again by itself, or that a person has to do it.
- **Send again:** only for a refused or a failed line. The other lines stay as they are, and the ledger never books a line twice.
- **API:** `GET /ledger-lines`, `POST /ledger-lines/{id}/repeat`.
- **Tests:** `ledger.test.tsx`, `ledger.spec.ts`, `screens.spec.ts`, `LedgerLineTests`, `LedgerAccessTests`.

## `/budgets` Budgets

- **Tabs:** the budgets of the departments come first. The annual plans stand beside them, see below. The tab stands in the address.
- **Who:** `ViewStockCosts` for the site. `ManageCosts` adds and changes, and `ViewTeams` finds the department.
- **List:** department, site, days, planned, spent and left, all counted by the server. More than planned is said in words. Costs in
  other currencies are named, not added.
- **Labour:** where labour is left out, the list explains why nothing is left to show. It never shows zero instead.
- **New plan:** needs a reason. The plans before it can be opened in the row.
- **API:** `GET` and `POST /budgets`, `PUT /budgets/{id}`.
- **Annual plans:** year, currency, sites, state and planned total. While nothing is approved, the amount of the draft says so. The
  filters for year and site stand in the address.
- **API of the annual plans:** `GET /annual-budgets`.
- **Tests:** `budgets.test.tsx`, `plans.test.tsx`, `costs.spec.ts`, `screens.spec.ts`, `BudgetTests`, `AnnualBudgetTests`.

## `/budgets/scenario` Maintenance scenario

- **Who:** `ManageWorkOrders` and `ViewStockCosts` for the site. The other pages of the costs show the link only to these people.
- **Question:** first and last day, site, and one active maintenance plan with another distance. All of it stands in the address.
  Without days it is the twelve months after this one.
- **Answer:** number of works and expected cost of both distances over the same days, and their difference in words. Then all
  works of the period, and what was spent on the same days a year before. Currencies are never added. A cost that nobody knows
  yet is "Not known yet", not 0.
- **Nothing changes:** the page says that a scenario changes no plan, and it sends no write.
- **API:** `GET /budget-scenarios`, `GET /maintenance-plans`.
- **Tests:** `scenario.test.tsx`, `budgets.spec.ts`, `screens.spec.ts`, `BudgetScenarioTests`.

## `/budgets/annual/new` New annual plan

- **Who:** `ManageCosts` in every site of the plan.
- **Fields:** year, currency, and lines with site, kind of cost, amount and an optional month. An amount without a month is spread
  over the twelve months, and the page says so.
- **Refusals:** a site that already has a plan for the year and the currency, and a month that a site and a kind have twice. The
  entries stay, and the wrong line says what is wrong.
- **API:** `POST /annual-budgets`.
- **Tests:** `plans.test.tsx`, `screens.spec.ts`, `AnnualBudgetTests`.

## `/budgets/annual/:id` One annual plan

- **Who:** `ViewStockCosts` for a site of the plan.
- **Figures:** planned, spent, open commitment, available and forecast of the version that counts, in total and by month, kind of
  cost or site. The drawing and the table hold the same numbers. Each color has its name beside it. While nothing is approved, the
  page says that the numbers show the draft.
- **Hidden numbers:** what the person may not see is "Not shown" with its reason, never zero. A sum that holds only a part says so.
- **Other currencies:** a table of their own. They are never added.
- **Open commitments:** each one leads to its order. It says whether the goods are still to come or lie in the store.
- **Versions:** state, planned total, dates and reason of each version, and what it holds. An amount that is spread evenly stands in
  one line. With `ManageCosts` in every site of the plan the draft is changed and, after a question, approved.
- **Filters:** tab, site, month, version and the kind of view stand in the address.
- **API:** `GET /annual-budgets/{id}/figures`, `GET /annual-budgets/{id}/commitments`, `GET /annual-budgets/{id}/versions/{number}`,
  `POST /annual-budgets/{id}/approve`.
- **Tests:** `figures.test.tsx`, `versions.test.tsx`, `budgets.spec.ts`, `screens.spec.ts`, `AnnualBudgetTests`.

## `/budgets/annual/:id/edit` Change an annual plan

- **Who:** `ManageCosts` in every site of the plan.
- **Draft:** the lines of the draft, or of the approved version while there is no draft. Then saving starts a new version, and the
  approved one goes on counting. From the second version on a reason is needed.
- **Conflict:** when somebody else was faster, the entries stay. The person decides to go on, and the page says what saving
  replaces.
- **API:** `GET /annual-budgets`, `GET /annual-budgets/{id}/versions/{number}`, `PUT /annual-budgets/{id}/draft`.
- **Tests:** `versions.test.tsx`, `screens.spec.ts`, `AnnualBudgetTests`.

## `/field-service` Field service

- **Calls:** telephone calls, requests of departments and requests of the portal in one table. A column tells them apart. Each
  row has the caller, who opened it, who has it, place, time, type of work, department, priority, state and delay. The delay
  counts from the target. No telephone number stands here; when there is one, only the opened call shows it.
- **Filters:** period, site, source, state, priority, type of work, measure, team, department of the caller and a search. They and
  the page stand in the address, so the way back from a call finds the same list. One button clears them. CSV and Excel
  files stand in the menu "More actions" and have the same rows as the list.
- **Day plan:** the people of one site on one day, their visits and the work that nobody has, all with the same filter. A person
  shows shifts, absences (also whether an outside system sent them), what they work on and the last place that they gave, always with its time and age. The page does not
  read again by itself: it says of which time it is, and a button reads it again. It is a list, because no map service is
  connected.
- **My visits:** the open or the past visits of the signed-in person. It needs neither a place of the device nor a map.
- **Who:** `ManageWorkOrders` for calls and day plan, `ViewWorkOrders` for the own visits.
- **Tests:** `web/src/features/fieldService/calls.test.tsx`, `web/src/features/fieldService/visits.test.tsx`,
  `web/e2e/fieldService.spec.ts`.

## `/field-service/calls/new` Take a call

- **Fields:** how the call came in, name, telephone number, department and document number of the caller, how to find the place, the
  point of the fault, and the fields of a work order. A request of a department needs its department. A point needs both
  numbers. A call makes exactly one work order, also when the answer is lost and the person sends it again.
- **Who:** `ManageWorkOrders`. Only the sites of this right are offered.
- **Tests:** `web/src/features/fieldService/calls.test.tsx`, `web/e2e/fieldService.spec.ts`.

## `/field-service/calls/:id` Call

- **Caller:** the telephone number, for people who plan the work of the site. Everybody else reads that there is one.
- **Actions:** give to somebody else with a reason, pause with a reason, continue paused work, reopen closed work with a reason,
  cancel, and comment. A pause stops a running timer. Neither "Continue" nor reopening starts or changes a timer.
- **Visits:** the visits of the work, and a new one. The proposals say from when somebody is free, how much is booked, and how far
  the last given place was, with its age. A person and a time can also be chosen without a proposal. All of it works with
  the keyboard.
- **Who:** `ManageWorkOrders` for the actions.
- **Tests:** `web/src/features/fieldService/calls.test.tsx`, `web/e2e/fieldService.spec.ts`.

## `/field-service/visits/:id` Visit

- **Steps:** the person of the visit says that they have arrived, and later that they have finished. The end of a visit does not submit
  or close the work.
- **Place:** the browser is asked once for the place, only when the person ticks the box and presses the button of the step.
  When there is no place, the step is saved all the same and a text says why. Only the person of the visit reads
  which of the own places are kept.
- **End without a finish:** a planner ends a visit that somebody has begun and nobody will finish, with a reason. No finish time and
  no length are made up.
- **Work out of sight:** a visit whose work the person may not see any more stays in the list without the work.
- **Who:** the person of the visit, and `ManageWorkOrders` of the site.
- **Tests:** `web/src/features/fieldService/visits.test.tsx`, `web/e2e/fieldService.spec.ts`.

## `/workforce` Workforce

- **Work:** the first tab. The work of today, or of chosen days, stands in columns by its state (new, read, started, paused, finished,
  cancelled) or by its person, first the work of nobody. The address keeps the view (`by`), the days, team, department and type.
- **Other states:** postponed work, work that waits for a review, requests that wait for approval, and rejected ones have counters. Pressing one shows
  its column (`also`). Nobody can move a request from here.
- **Moving a card:** by mouse, or with "Move" and "Assign", also with the keyboard. Both open the same dialog, which offers only the
  steps that the state and the server allow. Nothing changes before the dialog is confirmed. When somebody else has changed the work since the card was
  drawn, the server refuses and the dialog loads the current version.
- **Requests for support:** what waits for a planner of the site, each with a link to the page of the work.
- **People:** who can do work at the site, with skills, types of work and absences. An absence is removed after a question.
  An absence from an outside system says so and can only be changed there.
- **Shifts:** start, end, days and members. A shift that ends before it starts goes on after midnight, and the page says so.
- **Qualifications:** in the menu of a person: what the person has proof of, from which day to which, with one document.
  A renewal is a new entry. A day that cannot be read is refused, so it never counts as "no end".
- **Skills:** count in all sites and name the types of work that need them. A skill can need a qualification.
- **Service zones:** sites and places with their people. A place of another site is added after that site was chosen above the
  list. A zone that reaches into a site that the person does not plan is only shown.
- **Leave:** the requests of the site. The look at one shows the planned work and maintenance of these days, the critical work,
  and who could do it instead. The page says when this list is not complete. After an approval the dialog stays open, so that the
  work can be assigned again.
- **Affected work:** planned work whose person cannot do it any more, with the reason. Nothing changes hands by itself: the
  button opens the dialog for a person and a time.
- **Automatic assignment:** off, proposal or automatic, for each site. What a person assigned by hand stays.
- **My leave and qualifications:** the person asks for days, sees the decision and cancels. The page asks for no reason. Only a
  technician can ask, and the server refuses everybody else.
- **Own absence:** when another planner has to decide, the refusal links to the own leave.
- **Links:** to the work schedule and to the contradictions from outside systems, for people who plan work.
- **Who:** `ManageWorkOrders`. Changing skills needs `ManageCategories`. The own part needs only `ViewWorkOrders`, and who plans
  nothing sees nothing else.
- **Tests:** `workBoard.test.tsx`, `moves.test.ts`, `WorkDistributionTests`, `workforce.spec.ts`, `workforce.test.tsx`, `zones.test.tsx`, `qualifications.test.tsx`, `leave.test.tsx`, `leave.spec.ts`, `screens.spec.ts`.

## `/outside-people/conflicts` Contradictions from outside systems

- **Shows:** what an outside system sent about the people of a site and what does not fit our plan: who, why, when, and beside it what
  our plan says: the absence, the waiting request for leave, the shift or the proof of the same skill. Times stand on the clock of the site.
- **Filters:** the site, and open, accepted or refused. At first only what is open.
- **Decision:** accept lets the entry count when work is assigned, refuse leaves our plan alone. Neither changes a shift, a leave or a proof.
  A decided entry can be decided the other way.
- **Own entry:** the server refuses the decision about oneself, and the page links to the own leave.
- **Not shown:** the reason of an absence, the name of the outside system and its number for the person.
- **Limit:** the server sends only the entry from outside. Our side is read with the lists of the site, so a shift of another site does not
  appear, and the page says so.
- **Who:** `ManageWorkOrders`. Who plans no site sees that instead.
- **API:** `GET /outside-people/conflicts`, `POST /outside-people/conflicts/{id}/decide`, `GET /workforce`, `GET /shifts`, `GET /leave-requests`,
  `GET /workforce/{id}/qualifications`.
- **Tests:** `conflicts.test.tsx`, `outside-people.spec.ts`, `screens.spec.ts`.

## `/cleaning/rounds` Cleaning rounds

- **Shows:** program, zone, shift, state and how many places are cleaned.
- **Filters:** rounds with my places, state, site, and the program when the page of a program leads here. They stay in the
  address.
- **Buttons:** open a round, and go to the programs.
- **Tests:** `rounds.test.tsx`, `cleaning.spec.ts`, `screens.spec.ts`.

## `/cleaning/rounds/:id` One cleaning round

- **Shows:** the places in their order, products and equipment, the progress, and the rounds that belong to it: the one before,
  the make-up round and the round to clean again.
- **Next place:** the label is scanned, or its ten characters are typed. The label of another place is refused, and the place
  stays the next one. A place that was begun goes on without the label.
- **Leave out:** needs a reason. The server makes a make-up round for the place when the round has ended.
- **Missed:** when nobody began the round in time, it links to the round that the server made for all of its places.
- **Complete:** only when every place was cleaned. With two of three the page says that the round is not complete.
- **Check:** a person who did not clean in the round accepts it, or sends chosen places back with a reason. It happens once.
- **Nonconformity:** the place links to its photos and answers and to its one follow-up work, for people who may open that work.
- **Limit:** the photos and answers of a place open at `/inspections/:id`, which leads back to this round.
- **Tests:** `rounds.test.tsx`, `cleaning.spec.ts`, `notifications.test.tsx`, `screens.spec.ts`.

## `/cleaning/programs` Cleaning programs, `/cleaning/programs/new` and `/cleaning/programs/:id/edit` Form, `/cleaning/programs/:id` One program

- **Shows:** zone, shift, products, equipment, how often the rounds come, the next one, and the places in their order.
- **Form:** the zone comes first, then its free places. Each place has a procedure, a person and a hint, and the program
  can have a team. The order can be changed with the keyboard. The site stays after the first saving.
- **Refused:** the entries stay. What the server says about a place stands at that place until the list changes.
- **Start a round:** makes one on top of the planned ones. A repeated press after a lost answer makes no second one.
- **Limit:** the server refuses a procedure that does not ask for a photo before and one after. The picker offers it all the same.
- **Tests:** `programs.test.tsx`, `cleaning.spec.ts`, `screens.spec.ts`.

## `/reports/cleaning` Cleaning report

- **Who:** `ViewReports`. A person sees only the sites for which they have this right.
- **Shows:** one line for each zone and shift: rounds, complete rounds, places planned, cleaned, made up for and cleaned again.
  The counts are numbers in a table, without a picture or a color.
- **Filters:** first day, last day and site stand in the address. Without a choice it shows this week and the seven before it.
- **Days in the wrong order:** both days stay, the message stands at the last day, and the server is not asked.
- **Counting:** a round counts on the day on which it begins, in the time zone of its site. Places of a later round that makes
  up or cleans again add nothing to the planned ones.
- **Tests:** `report.test.tsx` of cleaning, `cleaning.spec.ts`, `problems.test.tsx`, `screens.spec.ts`.
## `/measurements` Measurements

- **Shows:** name, what is measured, the present value with its unit, the place, the team and the next reading. An open alarm,
  a late reading, readings that wait for a decision, and out of use are words.
- **Filters:** a text, the site, what is measured, the team, the days of the readings, only open alarms and only late readings.
  All of them stand in the address. The same table is a section of an asset and of a building, floor or area.
- **Who:** `ViewAssets`. The button for a new measurement needs `ManageWorkOrders`.
- **Tests:** `measurements.test.tsx`, `screens.spec.ts`.

## `/measurements/new`, `/measurements/:id/edit` Measurement form

- **Asks for:** an asset or a location, name, what is measured, unit and decimals, the measuring device, the time between
  readings, the next reading, and the subject, type and team of the work that asks for a late reading. `?asset=<id>` or
  `?location=<id>` fills in the place. Place, kind and unit stay as they are after the first save.
- **Device that the person cannot see:** the form does not name it, and saving keeps it.
- **Who:** `ManageWorkOrders`.
- **Tests:** `measurements.test.tsx`, `screens.spec.ts`.

## `/measurements/:id` Measurement

- **Shows:** the open alarm with its work, the present value, the limits of now, the next reading and the device. Below them are
  the chart, the readings, the alarms and the versions of the limits.
- **Chart:** the last 90 days, or a chosen time. A cross is a reading outside its limits, and a dashed line is a limit during its
  own time. The line has a gap where two readings are missing. The page also says the number outside in words.
- **Reading:** fits a phone. More decimals than allowed are refused, and nothing is rounded. A reading with a device out of use
  or after the end of its calibration waits for a decision, and does not count before it.
- **Decision and limits:** accepting and refusing need a reason. New limits are a new version, and the old ones stay.
- **Course:** only when a source sends to it. The use, the average, the lowest and the highest value for each hour or day, as a
  chart and a table of the same values. A gap is drawn as a gap and named, never as zero. The use inside gaps stands apart, and
  an estimated part is named.
- **Filters:** the period and the step of the course. They stand in the address, in the time zone of the site.
- **Who:** `ViewAssets` reads and enters readings. Decisions and limits need `ManageWorkOrders`.
- **Explanations:** when the organization has turned them on, whoever manages work can take the chosen days to the preview. Accepted
  notes stand below the course with the facts behind them, also after explanations were turned off.
- **Not there yet:** the page of a work order has no link to its measurement.
- **Tests:** `measurements.test.tsx`, `series.test.tsx`, `gaps.test.ts`, `newInsight.test.tsx`, `insightNotes.test.tsx`,
  `measurements.spec.ts`, `insights.spec.ts`, `screens.spec.ts`.

## `/energy` Energy use

- **Shows:** the energy by site and by asset for a period, in one unit. A submeter is named and is not in the total of its site.
  Incomplete values are named as incomplete, and the use inside gaps stands apart.
- **Filters:** the site and the period, at most 31 days. They stand in the address.
- **Who:** `ViewAssets`. Vendors see nothing.
- **Tests:** `series.test.tsx`, `energy.spec.ts`, `screens.spec.ts`.

## `/reliability` Risks of assets

- **Who:** everybody with `ViewAssets` in a site, for the risks of its assets. Observations that count repairs are shown only to a person with
  `ManageWorkOrders` in the site.
- **Shows:** a timeline of the unusual sensor values on this page of the list, and a table with the asset, the kind of risk, the confidence, the
  horizon, the proposed action and the time. The confidence is a word: Low, Medium, High or Insufficient. No probability is shown anywhere.
- **Filters:** site, kind, confidence, open or ended, and the asset of a link. All of them stand in the address.
- **Tests:** `risks.test.tsx`, `timeline.test.ts`, `screens.spec.ts`.

## `/reliability/risks/:id` One risk

- **Who:** like the list.
- **Shows:** the kind, the state, the confidence with its reason, the horizon, the method with its version, the observations beside the usual
  value, and the sensors, downtimes and repairs behind them. A stretch without values is hatched and called unknown, never normal. The server
  knows how many hours are missing, not when, so the bar shows a share.
- **Action:** a proposal in words. A person with `ManageWorkOrders` gets the way to a new work order. Nothing is ordered by itself.
- **Tests:** `risks.test.tsx`, `screens.spec.ts`.

## `/reliability/intervals` Interval proposals

- **Who:** `ManageWorkOrders`, for the plans of its sites.
- **Shows:** asset, present and proposed interval, state, confidence in a word and the time of the proposal.
- **Filters:** site, state, and the asset or the plan of a link. All of them stand in the address.
- **Ask for one:** on the page of an active maintenance plan without a draft. A plan has at most one open proposal, and the page leads to it.
- **Tests:** `intervals.test.tsx`, `intervals.spec.ts`, `screens.spec.ts`.

## `/reliability/intervals/:id` One interval proposal

- **Who:** like the list. Costs are shown to a person with `ViewStockCosts`; the page says when they, or the labour in them, are left out.
- **Shows:** the present plan beside the proposed one by interval, work, downtime and cost of a year, and what the proposal rests on.
- **Accept:** says what changes, and that nothing has changed yet. Only the interval of the plan changes, as a new version with the reason.
- **Reject:** needs a reason. The plan stays as it is.
- **Refused:** every change of the plan, also a draft, makes an open proposal impossible to accept. The page then says to publish the draft, to
  reject this proposal and to ask for a new one, and it leaves out the button.
- **Tests:** `intervals.test.tsx`, `intervals.spec.ts`, `screens.spec.ts`.

## `/reliability/analyses` Failure analyses

- **Who:** `ViewAssets`. Adding and changing need `ManageAssets` in the site of the asset, and for the whole organization when the analysis is
  about a category.
- **Shows:** kind of failure, asset or category, effect, cause, control and three ratings. Their product orders the list and is no probability.
- **Filters:** site, asset, category and state. With an asset the list also holds what is said about its category.
- **Dialogs:** a new analysis, a change with its reason, and the history with the values before each change.
- **Tests:** `analyses.test.tsx`, `screens.spec.ts`.

## `/machine-codes` Codes of machines

- **Shows:** code with its system, meaning, what it opens, work type, category and priority. "Without a meaning" is a word. The page says
  that a code which a machine sends for the first time comes here by itself.
- **Filters:** with or without a meaning. It stands in the address.
- **New and change:** a dialog. System and code never change. It says that only the mark "Downtime" opens a downtime and one work order,
  and that the work is not assigned to anybody. Work type, category and priority are asked only with this mark.
- **Refused:** a code of the same system that is in the table already. The reason stands at the field.
- **Who:** `ManageWorkOrders` in any site reads. New and change need it in the whole organization, and the page says so.
- **API:** `GET` and `POST /machine-codes`, `PUT /machine-codes/{id}`.
- **Tests:** `codes.test.tsx`, `machines.spec.ts`, `screens.spec.ts`.

## `/machine-devices` Connected machines

- **Shows:** key of the machine with its system, asset, in use or not. The page says that ProteoFM only reads and never sends a command to
  a machine.
- **Filters:** site. It stands in the address.
- **Connect a machine:** a dialog with site, asset, system and key. The asset of a connection never changes: a wrong one is taken out of use,
  and then the key can be connected again.
- **Out of use and back:** both ask first.
- **Refused:** a key of the same system that is in use already. The reason stands at the key.
- **Who:** `ViewAssets` in the site of the asset. Connecting and the actions of a row need `ManageWorkOrders` there.
- **API:** `GET` and `POST /machine-devices`, `PUT /machine-devices/{id}`.
- **Tests:** `devices.test.tsx`, `machines.spec.ts`, `screens.spec.ts`.

## `/machine-events` Machine messages

- **Shows:** code with its meaning, asset with the key of the machine, start or end and the kind, when it happened and when it was received.
  Both times are those of the site, and the page says so. The newest message stands first.
- **Needs a look:** each reason stands in words together with what to do next. A message that was checked names the person, the time and the
  note.
- **Filters:** site, and "Needs a look". Both stand in the address.
- **Mark as checked:** a dialog that needs a note. It changes neither the alarm nor the downtime, and says so.
- **Who:** `ViewAssets` in the site of the asset. The check needs `ManageWorkOrders` there.
- **API:** `GET /machine-events`, `POST /machine-events/{id}/review`.
- **Tests:** `events.test.tsx`, `machines.spec.ts`, `screens.spec.ts`.

## `/channels` Sensor channels

- **Shows:** name and what is measured, the meter or the measurement with the word whether the channel counts for it, the place,
  the source with its system, the unit and the time of the last value. Silent, out of use and read by hand are words.
- **Filters:** the site. It stands in the address.
- **Who:** `ViewAssets`. The button for a new channel needs `ManageWorkOrders`.
- **Tests:** `channels.test.tsx`, `screens.spec.ts`.

## `/channels/new`, `/channels/:id/edit` Channel form

- **Asks for:** the meter or the measurement, name, what is measured, unit, the source, and whether another meter of the site
  counts the same use. A machine and a gateway also have a system, a name in it and the time between two values.
- **Since when:** a machine and a gateway may name the moment since which the sensor is at this machine.
- **A sensor from another machine:** the address names its last channel. The form then knows the system, the name in it, the unit
  and the time between two values, and says that the values so far stay with the last machine. The moment is needed, and one
  before the removal is refused at the field. A sensor that is still at its machine leads to its channel instead.
- **Wrong unit:** the server refuses it, and the reason stands at the field.
- **Later:** meter, source and unit stay as they are after the first save. A channel can be put out of use, and its values stay.
  A channel whose sensor was removed stays out of use, and the form says so in place of the choice.
- **Who:** `ManageWorkOrders`.
- **Tests:** `channels.test.tsx`, `sensors.test.tsx`, `channels.spec.ts`, `pilots.spec.ts`, `screens.spec.ts`.

## `/channels/:id` Channel

- **Shows:** the state in words, the meter, the place, the unit, the source and the time of the last value. Which channel of the
  meter counts, since when, by whom and why.
- **Choice:** another channel counts only after a question and a reason. The question says that two channels of one meter never
  count twice.
- **Where the sensor was:** each place with its machine, from when to when, who removed the sensor and why. When a place belongs
  to a site that the person may not see, one sentence says only that there are such places.
- **Removing the sensor:** asks for the moment and the reason, and says before that the values until then stay with this machine
  and that later ones are refused. After that the channel says when the sensor left, leads to the
  form for its next machine, and has no test, no example and no removal.
- **Reset:** a counter that shows less than its last reading leads to the entry of a reset at the meter.
- **Test of the connection:** a button asks for the state. Eight states stand in words, each with the next step. The page says that
  the connection only reads and never sends a command to a machine.
- **Lost connections:** noticed as lost, back since and the last value before, one that still lasts first. The page says that
  missing values do not mean that the machine stood still, and that a counter goes on where it was. A connection that nobody
  waited for any more says when the channel went out of use.
- **Example:** a person enters values as the source would send them, and reads what would happen with each. Nothing is stored.
- **Values:** the values of the source by page, the newest first, with their quality in words. Single values are kept for 90 days.
- **Filters:** the quality. It stands in the address.
- **Who:** `ViewAssets` reads. The choice, the removal, the test and the example need `ManageWorkOrders`.
- **Tests:** `channels.test.tsx`, `sensors.test.tsx`, `channels.spec.ts`, `pilots.spec.ts`, `screens.spec.ts`.

## `/security/patrols` Patrols

- **Shows:** route, shift, time, state, and how many points were visited and missed. The same people see a patrol who see a round
  of inspections at the site.
- **Filters:** patrols with my points, state, site, and the route when its page leads here. They stay in the address.
- **Tests:** `patrols.test.tsx`, `security.spec.ts`, `screens.spec.ts`.

## `/security/patrols/:id` One patrol

- **Shows:** the points in their order, who walks them, when each one was visited, and which were missed.
- **Next point:** its label is scanned, or the ten characters are typed. The label of another place is refused, and the point stays
  the next one.
- **Location:** the page never asks for it. A point is confirmed while the location is off.
- **Leave out:** needs a reason, and the point counts as missed.
- **Missed:** a point is raised once when the time of the patrol is over. A later visit is kept, and the point stays missed.
- **Limit:** no patrol is made up for.
- **Tests:** `patrols.test.tsx`, `security.spec.ts`, `notifications.test.tsx`, `screens.spec.ts`.

## `/security/routes` Patrol routes, `/security/routes/new` and `/security/routes/:id/edit` Form, `/security/routes/:id` One route

- **Shows:** site, shift, how often the patrols come, the next one, and the points in their order.
- **Form:** the site comes first, then its places. One place can stand in a route more than once. The site stays after the first
  saving. A patrol that exists already keeps its points when the route changes.
- **Start a patrol:** makes one on top of the planned ones. A repeated press after a lost answer makes no second one.
- **Tests:** `patrolRoutes.test.tsx`, `security.spec.ts`, `screens.spec.ts`.

## `/security/incidents` Security incidents

- **Who:** `HandleIncidents`, for the sites where a person holds it. Everybody else gets "not allowed", and the menu does not name
  the page. No search, export, count or notice tells them about an incident.
- **Shows:** severity, title, state, site, holder and time.
- **Filters:** severity, state and site stand in the address.
- **Record:** site, place, severity, title, words and time. The time counts on the clocks of the site.
- **Tests:** `incidents.test.tsx`, `closedPages.test.tsx`, `security.spec.ts`, `screens.spec.ts`, `IncidentAccessTests`.

## `/security/incidents/:id` One security incident

- **Shows:** what happened, the holder, the response, the evidence, the notices that went out and everything in its order.
- **Answer and resolve:** need words. The first answer ends the chain of notices.
- **Review:** a supervisor who neither recorded nor answered the incident closes it, or sends it back with a reason.
- **Evidence:** files are added until the incident is closed. Reading one asks for the same right again.
- **Without the right:** the page looks as if the incident did not exist.
- **Tests:** `incidents.test.tsx`, `security.spec.ts`, `screens.spec.ts`, `IncidentTests`, `IncidentNoticeTests`.

## `/security/handovers` Handover of a shift and `/security/handovers/:id` One handover

- **Who:** `HandleIncidents`.
- **Give:** names the site, the person who takes the shift, and a note. A site has one waiting handover.
- **Accept:** only the receiver. The button stands below the list of all incidents that are not closed, and says how many they are.
  When the list changed meanwhile, nothing is accepted and the new list is shown.
- **Withdraw:** the giver or a supervisor, after a question.
- **Limit:** the receiver gets no notice of a waiting handover. It stands in the list.
- **Tests:** `handovers.test.tsx`, `security.spec.ts`, `screens.spec.ts`, `SecurityHandoverTests`.

## `/security/visitors` Visitors

- **Who:** `ManageVisitors`.
- **Shows:** name, host, arrival, leaving, and when the record is deleted. Nothing else is asked for.
- **Filters:** who is here now or has left, and the site.
- **Delete before the time:** needs `ManagePersonalData`, and asks first.
- **Tests:** `visitors.test.tsx`, `security.spec.ts`, `screens.spec.ts`, `VisitorTests`.

## `/reports/patrols` Patrol report and `/reports/incidents` Incident report

- **Who:** `ViewReports`; the report of incidents also needs `HandleIncidents` at the same site.
- **Patrols:** patrols, points in time, late and missed, and the compliance. Points whose time is not over do not count.
- **Incidents:** for each severity how many there were, how many were answered, and how fast.
- **Filters:** first day, last day and site stand in the address.
- **Limit:** neither report has an export.
- **Tests:** `reports.test.tsx` of security, `security.spec.ts`, `problems.test.tsx`, `screens.spec.ts`.

## `/field/my-jobs` My jobs

- **Who:** the navigation shows it with `ViewWorkOrders`. It lists only the unfinished work assigned to the person.
- **Order:** priority first, then the due date. Work without a due date comes last. The browser sorts, because the server
  lists the newest first.
- **Quick menu:** scan a label, report a problem in words or a photo, the messages, and the work schedule. Each entry shows only when the menu of the person has
  the page behind it. Sound is recorded inside the work, where a field rule asks for it.
- **Row:** subject, state, priority, number, place, asset and due date in the time zone of the site. Late work says so. The
  server decides what is late, with the same rule as the dashboard and the report: also work that waits for a review.
- **Start:** work that nobody has started yet starts from its row, and its page opens.
- **Tests:** `field.test.tsx`, `field.spec.ts`, `screens.spec.ts`.

## `/field/my-jobs/:id` One of my jobs

- **Who:** the technician who has the work. Everybody else can read it, gets a way to the work order, and has no action.
- **Actions:** only those that the state allows: seen and start, pause and submit, or continue. Returned work can be continued,
  because no timer runs then.
- **Procedure:** the bound version to read. Answering its questions is not possible yet.
- **Support and handover:** the page shows the same part as the page of the work order. A pause is another button and asks for nobody.
- **Pausing:** needs a reason. "Other reason" also needs a note.
- **Time by hand:** says whether it was work, travel, preparation or documentation. Time that the timer has measured already is
  refused (`work_order.time_overlap`).
- **Missing parts:** when the work may not start without its parts, the refusal is followed by the parts that are missing.
- **Submitting:** needs a summary, and a closure code if the category asks for one. The dialog says which photo counts: one
  that the person added after the start, a return or a reopening. A closed dialog keeps what was written.
- **Time and files:** time by hand uses the clock of the site. A time at which the clocks change is refused at the field. A photo or a document is added while the work is unfinished.
- **Field rules:** each condition says whether it is open, fulfilled, not certain or released, and offers its action: measure
  the place, open the camera, record a sound, confirm reading or watching, get a signature, enter a measurement.
- **Camera:** a refused or missing camera is named and records nothing. Only then a picture from the gallery can be added. It
  stays with the work, and the condition stays open. The page says that the source of a picture is not proven.
- **Place:** measured once, when the button is pressed, and shown with its distance and accuracy. An uncertain place asks for
  another measurement or for a planner.
- **Measurement:** the unit is never filled in. The value counts only with the unit of the rule.
- **Parts:** the same section as on the work order. The technician sees what is needed, reserved, used and available, sets the
  need, reserves and releases. Without `IssueStock` nothing is handed out or taken back, and without `ViewStockCosts` no cost
  stands there.
- **Lost connection:** the page says that the change is not confirmed. The next try sends the same key, so the server
  records it once. "Saved" shows only after an answer of the server. Recorded time cannot be deleted, so an entry without an
  answer stays, also in a closed dialog, until it is confirmed or the person decides to enter other time. Loading the page
  again forgets it. Without a connection the pages say so and offer another try.
- **Tests:** `field.test.tsx`, `conditions.test.tsx`, `field.spec.ts`, `fieldRules.spec.ts`, `screens.spec.ts`, `ExecutionTests`, `ClosureTests`,
  `workParts.test.tsx`, `parts.spec.ts`, `WorkPartTests`.

## `/trial` Free trial

- **Off:** without `Trial__Enabled` the page answers like an address that does not exist. No menu entry and no notice show.
  Samples that are still there can be removed at this address also after the operator has turned trials off. The page then stays and
  shows the result.
- **Who:** every member sees the state and what the end means. The server gives the start, the samples and the contact address only to an
  administrator of the whole organization, who also has the page in the menu.
- **State:** not started, running, ended and open, ended and read-only, or continued by the operator. The last day and the
  exact end are in the time zone of the organization. There is no countdown and no price. An open
  page reads the state again one time shortly after the end, and when somebody comes back to the window. It asks nothing by the
  clock before that, because each request keeps an idle session alive.
- **End:** nothing is deleted. While the trial runs, the server does not say what the operator chose for the time after it, so the
  page says that the operator decides. The last day of keeping data is shown when the operator set one.
  Before the start the page says for how many days data is kept after the end, or that there is no limit.
- **Samples:** the page shows how many records there are and when they were added. The page reads this again before the question
  opens. The question names how many samples have recorded time, and says that everything changed or entered on a sample is deleted
  too. Afterwards the page lists what stayed, by kind, and why. When the answer of the removal is lost, the page says so and offers
  another try. While the trial runs, a new set can be added when all samples are gone.
- **Mark:** lists, pages and choices of assets, asset categories, locations, work orders, maintenance and activities show the word
  "Sample" at each sample. Names of sites and assets without that information from the server, for example in reports, have no mark.
- **Notice:** one line with the exact end and its time zone above every page while the trial runs and after a read-only end. A refused change shows the text of
  `trial.ended` at its form, which keeps what was typed.
- **Tests:** `trialPage.test.tsx`, `samples.test.tsx`, `trial.spec.ts`, `screens.spec.ts`, `TrialTests`, `SampleTests`.

## Not found, not allowed, broken

- **Tests:** `shell.test.tsx`, `screens.spec.ts`. An unknown address, a missing right and an unexpected error each
  have a page with a way back.

## `/trial/evidence`, `/trial/form` and `/trial/table`

Only in development and test builds. They try components before features need them. `tools/build.sh` refuses a
production build that contains them. The first one shows `PhotoMarks` and `SignatureField`, which inspections take evidence
with. **Tests:** `trial.test.tsx`, `flows.spec.ts`, `evidence.spec.ts`.

## Closed pages

- An address of the menu that the menu of this person does not have shows "This page is not open to you" and asks the server for
  nothing. Pages below an entry are decided by the server, which refuses the data in every case.
- Three pages stay open by a link, because the server lets more people read them than change them: `/admin/categories` with
  `ViewAssets`, `/admin/request-catalog` with `ViewLocations` and `/inspection-programs` with `ViewWorkOrders`.
- **Tests:** `closedPages.test.tsx`, `workforce.spec.ts`.
