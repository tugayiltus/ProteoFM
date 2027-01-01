# Errors

Every refused request gets problem details (`application/problem+json`) with a `code`. Codes are stable; texts are not part of the contract. The client translates the code into five languages. `redirect` means that a sign-in through a provider returns to the web app with the code in `error`.

`ReferenceTests` compares this list with the code and with the texts of the web app.

| Code | Status | Text in English | Note |
| --- | --- | --- | --- |
| `asset.code_taken` | 409 | This code is already in use. | A code is unique in the organization. |
| `asset.inactive` | 409 | This asset is out of use. Its status cannot change. | The operating status of a deactivated asset is changed. |
| `asset.has_children` | 409 | This asset has active parts. Take them out of use first. | An asset with active parts cannot be deactivated. |
| `antiforgery.invalid` | 400 | Your session has changed. Load the page again. | The `X-CSRF-TOKEN` header is missing or belongs to another session. Get a new one from `GET /api/v1/antiforgery`. |
| `approval.not_yours` | 403 | This step waits for another person. If that person cannot decide any more, pass the step on. | A step is decided by its approver. Somebody else can pass it on once the approver lost the right or let the time pass. |
| `approval.step_open` | 409 | This request still waits for an earlier approval. | The last approval, or a refusal in its place, comes after the steps of the rule. |
| `auth.access_revoked` | 403, redirect | Your access has ended. Sign in again. | The identity is known, but its membership has ended. |
| `auth.federation_failed` | 401, redirect | The sign-in was not accepted. Your administrator may have to approve it first. | The answer of the provider did not pass the checks. The log has the reason. |
| `auth.forbidden` | 403 | You are not allowed to do this. | The role does not allow the action. |
| `auth.identity_linked_elsewhere` | 409, redirect | This sign-in is connected to another account. | One identity belongs to one account only. |
| `auth.identity_not_linked` | 403, redirect | This sign-in is not connected to an account yet. Your administrator can approve it. | A request for the administrator has been stored. |
| `auth.invalid_credentials` | 401 | The details are not correct. | The answer is the same for an unknown address, a wrong password and a locked account. |
| `auth.logout_token_invalid` | 400 | – | Sent to the provider only, so there is no text for people. |
| `auth.mfa_invalid` | 401, 400 | The code is not correct. | 401 at sign-in, 400 in the profile. |
| `auth.mfa_required` | 401, 400 | Enter the code for two-step sign-in. | 401 at sign-in, 400 in the profile. Send the request again with a code. |
| `auth.provider_unavailable` | 503, redirect | This sign-in is not available now. Try again later or choose another way. | The provider did not answer in time or is switched off. |
| `auth.reauthentication_required` | 403 | Sign in again with the way that this organization asks for. | The organization or the action needs another way of sign-in. |
| `auth.required` | 401 | Your session has ended. Sign in again. | There is no session, or it has ended. |
| `auth.token_invalid` | 400 | This link has expired or was already used. | A mailed link that is old, used or changed. |
| `auth.verification_failed` | 400 | The password or the code is not correct. | The current password was not confirmed. |
| `automation.limit_reached` | 409 | An organization can have at most 100 rules. | Counts rules that are stopped too. |
| `automation.name_taken` | 409 | There is already a rule with this name. | A name is unique among the rules of an organization. |
| `automation.not_in_force` | 409 | This rule is not in force any more. | Only a rule that runs can be stopped (ADR-0065). |
| `bulk.invalid_items` | 422 | Choose 1 to 50 different records. | The list of a bulk action is empty, too long, or names a record twice. |
| `category.attribute_in_use` | 409 | Assets have a value for this field, so its type and unit cannot change. | Remove the field and add a new one instead. |
| `category.code_taken` | 409 | This code is already in use. | A code is unique in the organization. |
| `cleaning.no_photos` | 422 | The procedure has to ask for a photo before the work and one after it. | The newest version of the procedure has no required photo in the phase before the work or in the one after it. In a form, `errors` names the field. |
| `cleaning.not_confirmed` | 409 | Scan the label of this place first. | The inspection of a place of a cleaning round begins with the label of the place. |
| `cleaning.not_to_check` | 409 | This round cannot be checked now. Load it again. | The round has not ended, or somebody has checked it already. |
| `cleaning.only_left_out` | 422 | A place of a cleaning round can only be cleaned or left out. | "Does not apply" does not exist in cleaning. A place that is not cleaned is left out and made up for. |
| `cleaning.own_work` | 403 | Another person has to check this round, because you cleaned in it. | Whoever confirmed a place of the round or handed one in cannot check the round. |
| `cleaning.work_exists` | 409 | There is already open work for this place. | What was reported at the place already has open work. A place of a program has one follow-up at a time. |
| `cleaning.wrong_place` | 422 | This is not the label of this place. Go to the place and scan its label. | The code is not the valid label of the next place. The answer does not say whether it belongs to another place. |
| `compliance_document.hidden_content` | 403 | This document holds forms or findings that you may not see. Somebody who plans the work can open it. | The person sees the work or the inspection, but not every form and finding in the record. The answer does not say what is hidden. |
| `compliance_document.not_ready` | 409 | The document is not ready yet. Try again in a few minutes. | The worker has not put the file into the store. |
| `compliance_document.nothing_to_repeat` | 409 | The document is already there or still being made. | It can be asked for again an hour after the last request, while there is no file. |
| `department.code_taken` | 409 | This code is already in use. | A code is unique in the organization. |
| `department.cycle` | 409 | A department cannot be below itself. | The new parent is the department or something below it. |
| `department.inactive` | 409 | This department or the one above is inactive. Activate it first. | Nothing new can be linked to an inactive department. |
| `escalation_rule_set.exists` | 409 | There are already rules for this scope. | The organization and each site have at most one set of levels. |
| `file.busy` | 503 | Another image is being prepared at the moment. Try again shortly. | Images are prepared one at a time, and an organization has one in work at a time. The same counts for prints with pictures. Another one of the organization was in work, the turn did not come in 45 seconds, or the image took longer than 20 seconds. Nothing was saved. |
| `file.dimensions` | 400 | This image is too large. At most 50 megapixels are possible. | Width times height counts, not the size in bytes. |
| `file.scan_failed` | 503 | This file cannot be checked at the moment, so it stays closed. Try again later. | The scanner does not answer or has broken off. The worker repeats the check on its own. |
| `file.scan_refused` | 409 | The check found harmful content in this file. It cannot be opened. | The scanner has refused the content. It is deleted at the end of the quarantine. |
| `file.scan_uncheckable` | 409 | This file cannot be checked, for example because it has a password, so it stays closed. Remove the password and upload it again. | The scanner cannot see all of the content: it is encrypted or goes beyond a limit. It is not tried again, and the file stays until somebody deletes it. |
| `file.scan_waiting` | 409 | This file is still being checked. Try again shortly. | Nobody can open a file before the scanner has passed it. |
| `file.too_large` | 413 | This file is too large. At most 20 MB are possible. | The gateway answers with it too, for every request that is too large. |
| `file.type` | 400 | This file cannot be used. Choose a JPEG, PNG or WebP image or a PDF document. | The type is unknown, or the content does not match it. A logo has to be an image. Only work takes a sound: MP3, MP4, Ogg or WAV, recognized by its content. Only a procedure takes a video: MP4 with a picture track, sent as `video/mp4`. |
| `guest.closed` | 409 | This link was already withdrawn. | A link is withdrawn once. |
| `guest.invalid` | 400 | This link is not valid any more. Ask the organization for a new one. | The answer is the same for an unknown, expired or withdrawn code, for an inactive place, and after the end of a trial. |
| `guest.limit` | 409 | Too many requests came in here. Try again later. | It counts for one link in an hour and for the organization in a day, for requests and for photos. |
| `guest.unknown` | 404 | There is no request with this key. Check the address that you kept. | The answer is the same for every unknown key. |
| `idempotency.in_progress` | 409 | The same request is still running. Wait a moment. | Send it again a little later. |
| `idempotency.key_invalid` | 400 | The request cannot be repeated safely. Load the page again. | The key is empty or too long. |
| `idempotency.key_required` | 400 | The request cannot be repeated safely. Load the page again. | Opening an organization needs the header `Idempotency-Key`. |
| `idempotency.mismatch` | 422 | This request was already sent with other content. Load the page again. | The key was used for other content. |
| `idempotency.replayed` | 409 | This request was already carried out. | The header `Location` has the address of the first result. |
| `images.unavailable` | 503 | Images cannot be prepared at the moment. Try again later. | The image service does not answer, or its answer is not a proper image. Nothing was saved. Documents are not affected. |
| `import.closed` | 503 | The import is switched off at the moment. | The operator can switch it off. Finished imports can still be read. |
| `import.empty` | 400 | The file has no rows. | A row of empty cells does not count. |
| `import.encoding` | 400 | The file is not in UTF-8. Save it as CSV UTF-8 and choose it again. | |
| `import.expired` | 409 | This preview is too old. Choose the file again. | The worker removes the rows of a preview after a day. |
| `import.file_invalid` | 400 | The file cannot be read. Choose a CSV file. | The request is not a form with a file. |
| `import.file_too_large` | 413 | This file is too large. At most 2 MB are possible. | The gateway answers with it too. |
| `import.format` | 400 | The file is not a valid CSV file. Check the quotes in the row that is named. | `errors` names the row, such as `rows.3`. The headers are row 0. |
| `import.has_errors` | 409 | The file has errors. Correct them and choose the file again. | One faulty row stops the whole file. |
| `import.mapping` | 400 | Choose a field for each column, or leave the column out. | `errors` names columns by their number, such as `columns.2`, and missing fields, such as `fields.code`. |
| `import.not_found` | 404 | This import does not exist, or you cannot see it. | |
| `import.outdated` | 409 | Something has changed since the preview. Choose the file again. | A parent, a category, a member or another record that the rows depend on. |
| `import.people_quota` | 409 | At most 200 people can be imported in 24 hours. Try again later. | It counts for the whole organization. An invitation that was withdrawn still counts. |
| `import.separator` | 400 | The file uses commas and semicolons in the headers. Use only one of them. | |
| `import.too_many_columns` | 400 | The file has too many columns. At most 256 are possible. | |
| `import.too_many_rows` | 400 | The file has too many rows. At most 5,000 are possible, and 200 for people. | |
| `invitation.already_member` | 409 | This person is already a member. Closed access can be opened again under Members. | The answer does not tell whether the access is closed. |
| `invitation.closed` | 409 | This invitation has already been accepted or withdrawn. | Only an open or expired invitation can be sent again or withdrawn. |
| `invitation.early_limit` | 409 | A new organization may write to only a few addresses in its first days. Try again later. | Invitations, messages sent again, imported people and the messages of join links count together in the first days. When it is reached, nothing is stored. |
| `invitation.facility_inactive` | 409 | A site of this invitation is inactive. Invite the person again for another site. | An inactive site takes no new member. |
| `invitation.invalid` | 400 | This invitation is not valid any more. Ask for a new one. | The answer is the same for an unknown, used, expired, withdrawn or replaced code, and when the inviter has lost the right. |
| `invitation.not_found` | 404 | This invitation does not exist, or you may not see it. | Also the answer for an invitation outside of the own sites. |
| `invitation.other_account` | 409 | This invitation is for another person. Sign out and open the link in the email again. | The signed-in account has another address than the invitation. |
| `invitation.pending` | 409 | There is already an open invitation for this address or number. Send it again instead. | One address has one open invitation in an organization. |
| `invitation.sign_in_required` | 409 | There is already an account with this address. Sign in to accept the invitation. | Only who holds the code gets this answer. |
| `join.address_required` | 409 | Confirm your email address first, or sign in. | The code of a link proves no address. A guest needs the code from the message. |
| `join.already_member` | 409 | This person is already a member. Closed access can be opened again under Members. | The answer does not tell whether the access is closed. |
| `join.closed` | 409 | This was already decided or withdrawn. | Only an open request can be decided, and a link is withdrawn once. |
| `join.facility_inactive` | 409 | The site of this request is inactive. Reject the request. | An inactive site takes no new member. |
| `join.invalid` | 400 | This link is not valid any more. Ask for a new one. | The answer is the same for an unknown, used, expired, withdrawn or full code, and for an inactive site. |
| `join.not_found` | 404 | This does not exist, or you may not see it. | Also the answer for a link or a request outside of the own sites. |
| `join.pending` | 409 | You have already asked to join. An administrator will decide. | One person has one open request in an organization. |
| `label.location_inactive` | 409 | This location is inactive. Activate it first. | An inactive location gets no new label. Its present one stays valid and still opens its history. |
| `label.revoked` | 409 | This label is no longer valid. Ask for a new one. | Only people who see the asset learn it. Others get `not_found`. |
| `location.code_taken` | 409 | This code is already in use. | A code is unique in its site, the code of a site in the organization. |
| `location.cycle` | 409 | A location cannot be below itself. | The new parent is the location or something below it. |
| `location.facility_fixed` | 400 | A location cannot move to another site. |  |
| `location.inactive` | 409 | The location above is inactive. Activate it first. |  |
| `location.parent_kind` | 400 | This kind of location does not fit there. | A building belongs to a site, a floor to a site or building, an area to any location. |
| `maintenance.conflict` | 409 | Another plan needs the same asset, person or team at this time. Choose another date. | Nobody can publish over a conflict. The conflicts of a plan have an address of their own. |
| `maintenance.wrong_state` | 409 | This is not possible in the present state of the plan or the period. Load it again. | For example a period of a suspended plan, or one whose work is closed. |
| `member.already_administrator` | 409 | This person is already an administrator. | The person has the role for the whole organization already. |
| `member.grant_scope` | 400 | An administrator role belongs to the whole organization, every other role to one site. |  |
| `member.handover_needs_password` | 409 | This person has no password of their own. An emergency administrator needs one, for when the sign-in provider is down. | Handing over replaces an emergency administrator only by a person with a local password. |
| `member.handover_not_possible` | 409 | Choose another member whose access is open. | The person is the one who asks, or the access is closed. |
| `member.last_admin` | 409 | The organization needs at least one administrator. | Changing roles or closing the access would leave no active administrator. |
| `member.last_emergency_admin` | 409 | This is the last emergency administrator. Without them nobody can sign in when the sign-in provider is down. | The person is the last active local administrator for emergencies. |
| `member.not_found` | 400 | No member has this email address. |  |
| `mfa.already_enabled` | 409 | Two-step sign-in is already on. |  |
| `mfa.not_enabled` | 409 | Two-step sign-in is off. |  |
| `not_found` | 404 | This item does not exist any more. | Also the answer for things of other organizations. |
| `onboarding.address_required` | 403 | Confirm your email address first. | There is neither a session nor a confirmed address in this browser. |
| `onboarding.closed` | 503 | New organizations cannot be opened here. Ask the operator of this server. | The setting `Onboarding__Enabled` is off, which is the default. |
| `onboarding.limit_reached` | 409 | You have opened several organizations recently. Try again in some weeks. | `Onboarding__MostOrganizationsPerPerson` within `Onboarding__PersonWindowDays` is used up. |
| `onboarding.other_person` | 403 | Another person had started a registration in this browser. It has ended here. Go on with your own account. | The browser held the registration of somebody else beside a session. The answer deletes that registration, so the next request is for the signed-in person. |
| `organization.not_found` | 404 | This organization does not exist. | Also the answer when the person is not a member. |
| `part.code_taken` | 409 | This SKU or barcode is already in use. | The SKU or the barcode of a part is unique in the organization. |
| `part.inactive` | 409 | This part is out of use. Choose another one. | A part out of use comes in no more and is held for no work. What is left can still go out. |
| `part.link_exists` | 409 | This link already exists. | The two parts, or the part and the asset, are linked already. |
| `part.unit_in_use` | 409 | This part is already in use, so its unit cannot change. | The unit of a part stays once it has stock, a movement or a need. |
| `provider.domain_has_default` | 409 | Another connection is already the default for this domain. |  |
| `provider.duplicate` | 409 | A connection with this name already exists. |  |
| `provider.not_tested` | 409 | Run a successful test first. | The current revision has not passed a test. |
| `rate_limited` | 429 | Too many attempts. | The header `Retry-After` says how many seconds to wait. |
| `purchase.already_requested` | 409 | This is more than what is still missing. Load the page again. | What the job reserved, used, requested and ordered counts already. The same shortage is not bought twice. |
| `purchase.category_taken` | 409 | Another queue of this site already has one of these categories. | A category leads to one purchasing queue of a site. |
| `purchase.more_than_ordered` | 409 | This is more than what the order still expects. | All receipts of a line together are never more than its quantity. Revise the order to buy more. |
| `purchase.more_than_received` | 409 | This is more than what is left of this receipt. | Part of the receipt already went back. A receipt is reversed only while all of it is there. |
| `purchase.offer_expired` | 409 | This offer does not hold today. Choose another one. | The offer has expired, does not hold yet or was withdrawn. |
| `purchase.outdated_version` | 409 | Goods arrive only for the version of the order that was approved and sent last. Load it again. | The receipt names an old version, or the present one was not approved and sent. |
| `purchase.own_order` | 403 | Somebody else has to decide about your own order. | Whoever wrote or submitted an order neither approves nor rejects it. |
| `purchase.queue_name_taken` | 409 | This site already has a queue with this name. | The name of a purchasing queue is unique at its site. |
| `purchase.request_taken` | 409 | Another order already has one of these requests, or it was cancelled. | A request belongs to one order at most. |
| `purchase.vendor_code_repeated` | 409 | The offer names the same product code twice. | A product code of the vendor stands once in an offer. |
| `purchase.wrong_status` | 409 | The purchase is in another state by now. Load it again. | The step does not fit the state of the order, the request or the offer. |
| `asset.place_inactive` | 409 | The site or the place of this asset is out of use. Choose another place first. | An asset comes back into use or moves to a place that is inactive. |
| `asset_transfer.already_accepted` | 409 | This site has already accepted the move. | A site accepts the same move twice. |
| `asset_transfer.closed` | 409 | This move has already ended. Load it again. | A step is taken on a move that is complete, refused or cancelled. |
| `asset_transfer.has_parts` | 409 | This asset has parts. Move them or take them off first. | An asset with parts below it does not move, because they would stay at the old site. |
| `asset_transfer.open` | 409 | A move of this asset is already waiting. | An asset has one open move at a time. |
| `asset_transfer.second_person` | 409 | Somebody else has to accept for the other site. | The same person accepts a move for both sites. |
| `asset_transfer.serial_clash` | 409 | Another asset of the new site has this serial number. Choose what happens with it. | The new site accepts without a choice: keep the number, replace it or clear it. |
| `asset_transfer.still_running` | 409 | Something still runs for this asset at the old site. End it first. | A maintenance plan, a meter, a downtime or a checkpoint of an inspection is still active. |
| `annual_budget.no_draft` | 409 | This plan has no draft. Change the plan first. | Only a draft is approved. Writing a change of the plan makes one. |
| `annual_budget.overlaps` | 409 | One of these sites already has a plan for this year and this currency. | A site stands in one plan for each year and currency. |
| `budget.overlaps` | 409 | This department already has a budget for part of this time. | Budgets of one site, department and currency do not share a day. |
| `cost.already_counted` | 409 | The cost of this job of a vendor is already counted. | A job of a vendor is paid once. Take the first line back to correct it. |
| `cost.already_reversed` | 409 | This cost was already taken back. | A line is taken back once. |
| `cost.not_reversible` | 409 | Only a cost that somebody entered can be taken back here. | Time and parts are corrected where they were recorded. A line that takes back another one stays. |
| `cost.order_already_counted` | 409 | This order is already counted with its goods. | The parts of an order become a cost when work uses them. An invoice for the same order is no second expense. |
| `registration.invalid` | 400 | This link is not valid any more. Ask for a new email. | The answer is the same for an unknown, used or expired code. |
| `report.export_too_large` | 422 | This report has more than 10,000 records. Choose a shorter period or more filters, then try again. | A file is never cut. |
| `report.range` | 422 | This period is too long for the report. Choose fewer days. | The catalogue names the longest period of each report as `longestRange`. |
| `report.unavailable` | 409 | This report cannot be opened yet, because its records are not kept. | The report stands in the catalogue with its reason, so that nobody looks for it in vain. |
| `dashboard.limit_reached` | 409 | You can keep 20 dashboards. Remove one first. | The limit counts for each person. Shared dashboards of others do not count. |
| `dashboard.name_taken` | 409 | You already have a dashboard with this name. | A name is unique for each person. |
| `report_run.expired` | 409 | This link does not work any more. Wait for the next report or ask the person who planned it. | A link works for seven days after the message, unless the owner cancelled it. |
| `report_run.finished` | 409 | This is not possible any more, because the delivery has a result. | Only a failed or refused delivery is tried again. One that was refused or cancelled is not cancelled. |
| `report_schedule.limit_reached` | 409 | You can have 20 planned reports at a time. Stop one first. | Only the schedules that still run count, for each person. |
| `report_schedule.recipient_without_right` | 422 | Not every recipient can open this report. Choose other people. | The answer is the same for an unknown person, one of another site and one without the right. |
| `request.invalid` | 400 | The request is not valid. | The request cannot be read. |
| `request.rejected` | 4xx | The server has refused the request. | Any other refusal, for example 405 or 415. |
| `request.too_many_photos` | 409 | This request already has ten photos. | A request takes at most ten photos. |
| `calendar.draft_exists` | 409 | This calendar already has a draft. | A calendar has at most one draft at a time. |
| `calendar.published` | 409 | This version is published and stays as it is. Begin a new version. | A published version is never changed or deleted. |
| `closure_code.name_taken` | 409 | This name is already in use. | A name is unique among the closure codes, also the inactive ones. |
| `downtime.already_open` | 409 | A downtime of this asset is still going on. End it first. | An asset has one downtime without an end at most, also for two requests at the same moment. |
| `downtime.already_ended` | 409 | This downtime is already over. | Only a planner changes the end afterwards, with a reason. |
| `downtime.in_future` | 400 | This time has not come yet. | A downtime is recorded after it began, and ended after it was over. |
| `downtime.end_before_start` | 400 | The end has to be after the start. | A downtime has a length. |
| `downtime.failure_mode_taken` | 409 | This name is already in use. | A name is unique among the failure modes, also the inactive ones. |
| `request_category.name_taken` | 409 | This name is already in use. | A name is unique among the categories, also the inactive ones. |
| `request_category.has_maintenance_plan` | 409 | The category cannot become sensitive, because a maintenance plan names it. | Everybody with the maintenance rights reads a plan, also its older revisions, so each of them counts. Take another category for sensitive requests. |
| `request_category.site_without_team` | 409 | At a site with open work or requests, no active team with a member would handle this category. Name a team of that site and give it a member, or finish the work first. | Otherwise nobody could read this work. It comes when a category becomes sensitive or changes its teams, and when the last such team loses its members or is switched off. |
| `request_category.stays_sensitive` | 409 | A sensitive category stays sensitive. | Its requests were written for a small group, so nobody can open them to others later. |
| `request_category.wrong_parent` | 409 | The category cannot be placed there. Choose another parent category. | The parent is the category itself or below it, or the tree would be deeper than five levels. |
| `request_definition.archived` | 409 | This service is archived. Activate it first. | An archived service is not changed and not published. |
| `request_definition.changed` | 409 | This form has changed. Open the service again and check your answers. | A newer version was published while the person filled in the form. |
| `request_definition.faulty` | 409 | The form still has faults. Correct them before you publish. | The draft lists its faults and the fields that a request form does not support. |
| `request_definition.required` | 409 | Choose a service of this category for your request. | The category offers this person at least one service, so a request without a form is refused. |
| `request_definition.too_many_files` | 409 | A form can have at most ten file fields. Remove some before you publish. | Every such field takes one photo, and a request takes at most ten. |
| `request_routing.contradiction` | 409 | Two rules of the same rank fit the same requests but give different results. Change their order or their conditions. | Raised at the publication. `errors` names both rules as `rules.<id>`. |
| `quality_hold.already_isolated` | 409 | Somebody has already confirmed that this batch stands apart. | Somebody confirmed it before. The first confirmation stands. |
| `quality_hold.decided` | 409 | The decision about this batch was already taken. | A batch is released or rejected once. The decision cannot be changed. |
| `quality_hold.not_isolated` | 409 | Confirm first that the batch stands apart. | A batch is released only after somebody confirmed that it stood apart. It can be rejected at any time. |
| `result_link.closed` | 409 | This link was already withdrawn. | A link is withdrawn once. |
| `result_link.invalid` | 400 | This link is not valid. Ask the person who sent it for a new one. | The link never existed, ended or was withdrawn, or its place or organization is closed. The answer does not say which. |
| `result_link.not_handed_in` | 409 | Hand in the inspection first. | Only the result of a finished inspection can be shared. |
| `result_link.sensitive` | 409 | This work is sensitive, so its result cannot be shared. | Work of a sensitive category stays with its teams, and nobody outside reads about it. |
| `role.not_held` | 403 | You can only give permissions that you have yourself in the same place. | Nobody makes, changes, gives or takes a role with a permission that they do not have in the same place (ADR-0065). |
| `role_profile.limit_reached` | 409 | An organization can have at most 100 own roles. | Counts roles out of use too. |
| `role_profile.name_taken` | 409 | There is already a role with this name. | A name is unique among the own roles of an organization. |
| `sample.not_allowed` | 409 | This is a sample. It sends nothing, does not repeat and gets no maintenance plan. | Sample work is sent as a PDF or gets a rule for repeating, or a maintenance plan names a sample asset. |
| `saved_filter.name_taken` | 409 | You already have a filter with this name. | A name is unique for each person. |
| `saved_filter.limit_reached` | 409 | You can keep 50 filters. Remove one first. | The limit counts for each person. |
| `schedule.absent` | 409 | The person is not there at this time. Choose another time or person. | An absence covers a part of the time. |
| `schedule.already_booked` | 409 | This work already has a time. Move it instead. |  |
| `schedule.assignment_off` | 409 | The assignment help is off for this site. | The mode of the site is `Off`, so nobody can dispatch work there. |
| `schedule.estimate_missing` | 422 | This work has no estimate. Add one first. | A booking without a length takes the estimate. |
| `schedule.leave_closed` | 409 | This leave has already been decided or is over. | Only a waiting leave is decided, and only a waiting or approved one is cancelled. |
| `schedule.leave_overlap` | 409 | There is already a leave on these days. | Another waiting or approved leave of the same person has one of the days. |
| `schedule.left_by_hand` | 409 | A person took this work back by hand. Assign it by hand. | Only a reason in the pool. No request gets it as an answer. |
| `schedule.no_permission` | 409 | Nobody has the right to do this work here. | Nobody with the role of a technician may handle the work, or the chosen person may not. |
| `schedule.no_skill` | 409 | The person does not have the skill that this work needs. | For the assistant it means that no candidate has the skill. |
| `schedule.no_time` | 409 | Nobody who fits has enough free time in the next two weeks. |  |
| `schedule.no_work_type` | 409 | The person does not do this type of work. | For the assistant it means that no candidate does this type. |
| `schedule.no_zone` | 409 | The person does not serve this area. | The place lies in a service zone without the person, or in none while the person serves another part of the site. |
| `schedule.not_qualified` | 409 | The person has no valid qualification for the whole time of this work. | A needed skill asks for a qualification that is valid from the first to the last day of the booking. |
| `schedule.outside_shift` | 409 | The time is not inside a shift of this person. | The whole booking has to lie in one shift. |
| `schedule.own_leave` | 409 | Another planner has to decide about your own leave. | A planner decided about their own leave, or wrote or removed their own absence, while somebody else is active who may decide about it. Without such a person the planner decides alone. |
| `schedule.overlap` | 409 | The person already has other work at this time. | The database also refuses the second of two bookings at the same moment. |
| `schedule.policy_changed` | 409 | The rules for assigning work have changed. Load the preview again. | A dispatch names the version of the rules that the preview showed. |
| `schedule.same_shift` | 409 | Choose another shift for the handover. | Inside of one shift, a booking is moved and not handed over. |
| `schedule.shift_name_taken` | 409 | This site already has a shift with this name. |  |
| `schedule.skill_name_taken` | 409 | A skill with this name already exists. |  |
| `schedule.wrong_team` | 409 | This person is not in the team or department of the work. | A handover also names a new team when the work goes to its queue. |
| `schedule.zone_name_taken` | 409 | A service zone with this name already exists. |  |
| `server.error` | 5xx | The server has a problem. Try again later. | The log has the reason under the trace of the request. |
| `sla_policy.draft_exists` | 409 | There is already a draft for this scope. | The organization and each site have at most one draft at a time. |
| `sla_policy.published` | 409 | This version is published and stays as it is. Begin a new version. | A published version is never changed or deleted. |
| `status_name.taken` | 409 | Another state already has this name. Two states need different names. | A name is unique in each language (ADR-0065). |
| `stock.below_reserved` | 409 | Work holds more than this quantity. Release a reservation first. | A count cannot go below what is held for work. Release a reservation first. |
| `stock.not_enough` | 409 | There is not enough available in this bin. | The bin has less available than asked for. What is reserved is not available. |
| `stock.not_reserved` | 409 | This is more than what is still reserved. | An issue takes at most what is left of its reservation. |
| `stock.proposal_decided` | 409 | Somebody has already decided about this proposal. Load it again. | A proposed order is accepted or dismissed once. |
| `stock.reservation_closed` | 409 | This reservation has ended. | The reservation was used up or released. |
| `stock.return_too_large` | 409 | This is more than what was issued and has not come back yet. | All returns of one issue together are never more than what was issued. |
| `stock.serial_in_use` | 409 | This serial number is already in use. Check the number on the part. | A piece that was issued is in use until it comes back. The answer names no work, person, store or site (ADR-0072). |
| `stock.serial_not_issued` | 409 | This serial number was not issued here, or it is already back. | Only the pieces of an issue come back with it, and each of them once. |
| `stock.source_exists` | 409 | This store or this part already has a source. | A store and a part each have at most one source. Take the present one away first. |
| `stock.source_is_elsewhere` | 409 | Another system keeps these quantities. Change them there. | A store or a part has one authoritative source. ProteoFM changes such quantities only by a list of that source, and a list of another one is refused too. |
| `stock.wrong_code` | 409 | This code belongs to another part. Scan the part that is reserved. | The scanned code is neither the barcode nor the SKU of the reserved part. |
| `storage.unavailable` | 503 | Files are not available at the moment. Try again later. | The object store does not answer. Nothing was saved. |
| `suggestion.choice_needed` | 409 | Choose the asset first. More than one fits, or the match is uncertain. | Also the answer when the source names an asset that nobody has confirmed. Also the answer when a picture shows something else than the asset of the report. A person can also decide that the work has none. |
| `suggestion.decided` | 409 | Somebody has already decided about this suggestion. | A suggestion is approved or rejected once. The answer of `GET /suggestions/{id}` holds the decision. |
| `suggestion.source_changed` | 409 | The source has changed or is gone. Make a new suggestion. | An approval is for exactly the version of the source that the suggestion was made from. |
| `suggestion.work_exists` | 409 | There is already work for this, but you cannot see it. Ask its planner. | The finding or the alarm already has its work. Somebody who sees the work is led to it instead. |
| `insight.decided` | 409 | Somebody has already decided about this explanation. | A run is accepted or rejected once. |
| `insight.no_draft` | 409 | There is no text to edit or accept. | The answer is not there yet, it failed, or it was refused. |
| `insight.off` | 409 | Explanations are switched off in this organization. | The switch is off or no server for drafts is set (ADR-0085). Nothing was sent. |
| `insight.source_changed` | 409 | The data has changed. Start a new explanation. | A run and its acceptance are for exactly the data that was shown. |
| `insight.too_large` | 409 | There is too much data. Choose a shorter period. | More than 2000 readings or entries. |
| `insight.too_little_data` | 409 | There is too little data for an explanation. | Fewer than 5 readings, fewer than 3 entries of a report, or an inspection without any answer. Nothing was sent. |
| `insight.withheld` | 409 | This data is sensitive and is not sent. | Some of the data comes from sensitive work, and the organization has not allowed sending it. |
| `manual.asset_without_model` | 409 | This asset has no manufacturer or no model. Add both first. | Only a manual of exactly the manufacturer and the model is used, so nothing can fit. |
| `manual.edition_taken` | 409 | This manual already has this edition. | Two editions of one manual never have the same name. A withdrawn edition can be entered again. |
| `manual.file_not_ready` | 409 | The file of this manual is missing or not checked yet. | Only a file that passed the virus scan is sent to a server. |
| `manual.has_file` | 409 | This edition already has a file. Withdraw it and enter it again to use another one. | An edition takes one file, because steps name its pages. |
| `manual.none_fits` | 409 | There is no manual of exactly this manufacturer and model. | A manual of another model of the same manufacturer never counts. |
| `manual.not_in_force` | 409 | This manual is not in force. | It was withdrawn, has ended or has not started yet. Also the answer when it ended between the suggestion and the copy, or when the asset has another model now. |
| `manual.replaced` | 409 | There is already a newer edition of this manual. | A new edition follows the newest one only. |
| `manual.withdrawn` | 409 | This manual was withdrawn. | A withdrawn manual can be read, and nothing of it changes any more. |
| `manual_suggestion.copied` | 409 | Steps of this suggestion were already copied. Ask for a new one. | A suggestion is copied once. `GET /manual-suggestions/{id}` names the procedure. |
| `manual_suggestion.not_ready` | 409 | This suggestion has no steps to copy. | The server has not answered yet, or it failed. |
| `support_request.decided` | 409 | This request was already decided, or the work is with somebody else now. | Somebody decided first, or the work went to somebody else on another way. |
| `support_request.waiting` | 409 | A request for this work already waits for a decision. | One request of each piece of work waits at a time. |
| `team.inactive` | 409 | This team is inactive. Activate it first. | An inactive team takes no new members and no new leader. |
| `team.leader_not_member` | 409 | The leader has to be a member of the team. |  |
| `team.name_taken` | 409 | A team of this site already has this name. | A name is unique in its site. |
| `team.site_inactive` | 409 | The site is inactive. Activate it first. | An inactive site takes no new or activated team. |
| `transcript.confirmed` | 409 | These words have already become a request. | A recording makes exactly one request. The answer of `GET /transcripts/{id}` names it. |
| `transcript.limit` | 409 | You have ten recordings that are not sent yet. Send or delete one first. | Nothing is deleted by itself for a new recording. A draft that nobody sends goes after seven days. |
| `translation.changed_terms` | 409 | The translation has lost a code, a name, a unit or a number. It is not used. | A translation keeps all of them. As the `code` of a translation it means that the answer of the server was refused. |
| `translation.not_approved` | 409 | A person has to approve this translation first. | Safety instructions always need it, everything else when the organization wants it. As the `code` of a translation it means that the reader sees the original until then. |
| `translation.sensitive` | 409 | This text is sensitive and is not sent to the translation server. | Only the `code` of a translation in an answer with status 200, never a refusal. The organization can allow it in the settings. |
| `translation.source_changed` | 409 | The original has changed. Open it again before the approval. | An approval is for exactly one version of the original and of the glossary. |
| `translation.unavailable` | 409 | The translation server gave no answer. Try it again later. | Only the `code` of a translation in an answer with status 200, never a refusal. The worker asked three times, or the operator did not approve the host. |
| `trial.ended` | 403 | The trial is over. You can still read everything, but not change it. | `Trial__AtEnd` is `ReadOnly`. Reading, signing in, taking away access, deleting a file, suspending a maintenance plan, stopping a repetition, requests about personal data and removing the samples stay possible. A change of roles is refused only when it adds one. Teams and departments do not change, not even to remove somebody. |
| `trial.not_running` | 409 | Samples can be added only while the trial is running. | The trial has not begun, is over, or the operator ended its limits. |
| `trial.unavailable` | 503 | This server offers no trial. | The setting `Trial__Enabled` is off, which is the default. |
| `validation.failed` | 400 | Check the marked fields. | `errors` lists the fields. |
| `vendor.code_taken` | 409 | Another vendor already has this external code. | The external code of a vendor is unique in the organization. |
| `vendor.inactive` | 409 | This vendor is out of use. Choose another one. | A vendor out of use gets no job, no contract and no invitation. |
| `vendor.open_jobs` | 409 | The vendor still has open jobs at a site that you take away. | A site stays on the vendor while an open job stands there. Cancel or complete the job first. |
| `vendor.other_service` | 409 | This vendor does not cover this site or this kind of work. | The vendor covers other sites or other categories than those of the work. |
| `vendor_access.ended` | 409 | This access has ended. Invite the person again. | An ended access stays ended. A new invitation opens a new one. |
| `vendor_contract.ended` | 409 | This contract was ended and does not change any more. | A contract that was ended is a record. |
| `vendor_contract.not_open` | 409 | This contract does not hold today. Choose one that does. | A job needs a contract of this vendor that holds today, counted in the time zone of the organization. |
| `vendor_job.already_open` | 409 | This work is already with a vendor. | Work has one open job at a time. Complete or cancel it before another vendor gets the work. |
| `vendor_job.already_rated` | 409 | This job is already rated. | A job is rated once, and nobody can change a rating. |
| `vendor_job.needs_permit` | 409 | This work may not begin yet. Ask the organization that gave it to you. | The work needs a work permit, and nobody of a vendor is in the crew of one. The answer says nothing about the permit. Somebody without a part in the work can lift the need. |
| `vendor_job.not_finished` | 409 | Only a finished job can be rated. | A rating belongs to a job that was completed, not to one that was declined or cancelled. |
| `vendor_job.sensitive_work` | 409 | This work is confidential and stays inside the organization. | Work of a sensitive category belongs to a team of the organization, so it cannot go outside (ADR-0063). |
| `vendor_job.too_many_files` | 409 | This job has as many files as it can have. | At most 20 files are shared for a job, and a vendor adds at most 20. |
| `vendor_job.wrong_status` | 409 | This step does not fit the state of the job. Load it again. | The step does not follow from the state of the job. For example, only a submitted job is sent back. |
| `version.conflict` | 409 | Someone else has changed this in the meantime. | The request is based on an old `version`, or a copy names another version of a ready form than the application has. Load it again. |
| `warehouse.code_taken` | 409 | This code is already in use. | The code of a store is unique at its facility, the code of a bin in its store. |
| `warehouse.inactive` | 409 | This store or bin is out of use. Choose another one. | Nothing comes into a store or a bin that is out of use. |
| `warehouse.not_empty` | 409 | There is still stock here. Move it away first. | A store or a bin with stock stays in use. Move the stock away first. |
| `work_order_template.name_taken` | 409 | This name is already in use. | A name is unique among the templates, also the inactive ones. |
| `work_order_template.circle` | 409 | These templates would open each other in a circle. Choose another one. | A template would open itself, directly or over others. Inactive templates count too. |
| `work_order.template_overwrites` | 409 | The template would replace values of this work. Check them and confirm. | A template fills work that has other values, and nobody confirmed it. `errors` names the fields. Nothing is changed. |
| `procedure.archived` | 409 | This procedure is archived. Bring it back first. | An archived procedure is changed, published or bound to work. It can still be read and copied. |
| `procedure.code_taken` | 409 | This code is already in use. | A code is unique among the procedures, also the archived ones. |
| `procedure.file_in_use` | 409 | This file is in use in the draft or in a published version. | Only a file that neither the draft nor a version names can be deleted from a procedure. |
| `procedure.has_faults` | 409 | This draft cannot be used yet. Correct the marked faults first. | A draft with faults is published or previewed. The draft names each fault in `faults`. |
| `procedure.review_needed` | 409 | A manual behind this draft is not in force any more. Review its steps first. | `GET /procedures/{id}/manual-sources` names the steps. Somebody with the right to publish confirms them, or takes them out of the draft. |
| `procedure.too_many_files` | 409 | This procedure already has 100 files. | A procedure has at most 100 files, those of its earlier versions included. |
| `work_order.photo_required` | 422 | Add a photo of the finished work first. | The category asks for a photo that the assigned person added in the present round. |
| `work_order.closure_code_required` | 422 | Choose a closure code first. | The category asks for a closure code. |
| `work_order.time_required` | 422 | Less time is recorded than this category needs. Add the missing time. | The recorded time is below the least time of the category. |
| `work_order.too_many_files` | 409 | This work already has 100 files. | A piece of work has at most 100 files of its own. |
| `work_order.timer_running` | 409 | Your timer is already running for other work. Pause that first. | One person has at most one running timer, also with two devices. |
| `work_order.parts_missing` | 409 | Parts are missing for this work. Reserve them or change what the work needs first. | The work asks for its parts before it starts, and the site has too few of them. |
| `work_order.time_overlap` | 409 | The timer already measured part of this time. Enter only time that was not measured. | Time by hand covers a moment that the timer of the same person measured or still measures. |
| `work_order.wrong_status` | 409 | This has already been decided or changed. Load it again. | The state of the record does not allow the action. |
| `work_order.wrong_target` | 422 | This choice is not possible here. Choose something else. | The place, asset or category does not exist, is inactive or belongs to another facility. `errors` names the field. |
| `comment.too_many_mentions` | 422 | Mention at most 20 people. | A comment names more than 20 people. |
| `comment.wrong_mention` | 422 | Only people who can see this work can be mentioned. Choose again. | One of the people does not exist, is inactive, lost the right to see the work or is the author. |
| `control.inactive` | 409 | This control plan is out of use. Put it into use first. | The control plan is out of use, so nobody records a control for it. |
| `control.wrong_target` | 422 | This choice is not possible here. Choose something else. | The asset or the inspector does not exist, is inactive or does not fit the facility. `errors` names the field. |
| `control.already_assigned` | 409 | Somebody has this last control already, or it is over. Load the list again. | The last control was cancelled, or it has an inspection that was not cancelled. |
| `control.not_independent` | 409 | This person took part in the work. Choose somebody else for the last control. | The chosen person has or had the work, delivered it, recorded time on it, or corrected or verified a finding of it. |
| `control.prevention_required` | 422 | A last control failed. Write what keeps this from happening again. | The correction belongs to a finding of a last control, so it also needs a preventive action. `errors` names the field. |
| `conversation.person_gone` | 409 | The other person can no longer read messages here. | The other person of a conversation has no access any more. The history stays, and nobody writes into it. |
| `certificate.has_file` | 409 | This version already has a file. Renew the certificate to add another one. | A version of a certificate takes one file, because nothing of it changes later. |
| `environment.already_decided` | 409 | Somebody has already decided about these limits. | Limits are approved or refused once. A repeated decision changes nothing. |
| `environment.already_recorded` | 409 | This period already has its record. | The result of a period never changes. |
| `environment.already_renewed` | 409 | This document already has a renewal. | One document takes the place of one other, so what counts is never in doubt. |
| `environment.draft_waits` | 409 | Other limits still wait for a decision. New ones can follow after it. | An obligation has one draft of its limits at a time. |
| `environment.ended` | 409 | This obligation has ended. Set up a new one to go on. | What was owed in the past stays as it was. |
| `environment.form_changed` | 409 | The newest version of the form does not measure this value in the same unit any more. | A value in another unit cannot be held against the limits. |
| `environment.has_file` | 409 | This document already has a file. Add a renewal to add another one. | A document takes one file, because nothing of it changes later. |
| `environment.own_limits` | 409 | You wrote these limits. Another person has to decide about them. | Whoever writes the limits never approves or refuses them. |
| `calibration.already_recorded` | 409 | This measurement is already recorded. | The same device, name, reference value and moment were recorded before. Nothing was added, also no second finding. |
| `finding.critical_question` | 422 | The procedure calls this question critical, so its severity stays critical. | The procedure calls the question critical, so nobody lowers the severity. |
| `finding.no_work_type` | 409 | No work type is in use. Activate one first. | Corrective work needs a type. The type `corrective` comes first, then the oldest one in use. |
| `finding.not_independent` | 403 | Another person has to verify this, because you had a part in the correction. | Whoever is responsible, handed over a correction or did the corrective work cannot verify it. |
| `finding.order_open` | 409 | The corrective work is still open. Finish it first. | The corrective work has to be delivered, closed, rejected or cancelled before the correction is handed over. |
| `finding.wrong_state` | 409 | This finding has already moved on. Load it again. | The state of the finding does not allow the action. |
| `finding.wrong_target` | 422 | This choice is not possible here. Choose something else. | The place, asset or person does not exist, is inactive or does not fit the facility. `errors` names the field. |
| `inspection.already_handed_in` | 409 | This work was already inspected in this round. | An inspection was handed in since the work was begun, returned or opened again. Another one can begin after the work is returned or opened again. |
| `inspection.already_open` | 409 | This work already has an open inspection. | Work has at most one open inspection. Another one can begin after the cancellation, or when the work is returned or opened again. |
| `inspection.evidence_not_clean` | 409 | The check of the marked files is not finished, or a file was refused. Wait a moment, or remove the refused file. | `errors` names each field by its id. `FileWaiting`: the hand-in waits until the scan of the evidence and of the present signature is finished. `FileRefused`: nobody can sign while refused evidence stands there. |
| `inspection.hidden_field` | 422 | This question does not apply with the present answers. Load the inspection again. | An answer or evidence was sent for a field that the present answers hide. |
| `inspection.incomplete` | 422 | Something is still missing. Complete the marked questions first. | The hand-in was refused. `errors` names each field by its id, with names of `AnswerFault`: a missing or wrong answer, a missing signature, a failed item without its photo, or a step whose document and video the person has not confirmed. |
| `inspection.no_procedure` | 422 | This work has no procedure to fill in. | An inspection of work needs work that is bound to a version of a procedure. |
| `inspection.original_in_use` | 409 | An edited copy of this photo is still in the inspection. Remove the copy first. | The original of a marked photo stays as long as a copy of it counts. |
| `inspection.too_many_files` | 409 | This inspection takes no more files. | An inspection has at most 200 pieces of evidence, without those that were taken away and signatures that no longer count, and at most 1,000 with them. |
| `inspection.wrong_answer` | 400 | This answer does not fit the question. | `errors.answer` holds the name of the `AnswerFault`. |
| `inspection.wrong_serial` | 422 | This serial number does not belong to this work. Check the number on the part. | The hand-in names a piece that this work did not take and that its asset is not known to have. A piece of work that the person may not see counts as unknown. |
| `inspection.wrong_status` | 409 | This inspection does not take changes now. Load it again. | It is handed in or cancelled, was not begun, its work is not in progress, or the piece of evidence is already signed. |
| `field_rule.conflicts` | 409 | The rules contradict a category. Change the marked conditions or the category first. | A type that takes only live pictures at the hand-in meets a category that asks for any photo. `errors.conditions` holds the conditions, `errors.categories` the names of the categories. |
| `field_rule.document_required` | 422 | Read the document and confirm it first. | The rules of the type of work ask for the confirmation. `errors` names the conditions. |
| `field_rule.evidence_required` | 422 | Add a file as evidence first. | The rules of the type of work ask for a file of the assigned person. |
| `field_rule.has_faults` | 409 | The rules still have mistakes. Correct the draft first. | A draft is published only without faults. The answer of the draft names them. |
| `field_rule.live_picture_required` | 422 | Take a picture with the camera first. A file from the gallery does not count. | A picture from the gallery or a refused camera permission does not fulfil the condition. |
| `field_rule.measurement_required` | 422 | Enter the final measurement first. | The rules of the type of work ask for a value with its unit. |
| `field_rule.own_exception` | 409 | Somebody else has to decide this. It is about your own work. | Nobody releases a condition of the own work, reviews the own place or changes the type of the own work while its rules have conditions. |
| `field_rule.place_no_center` | 422 | This place has no center yet. Ask a manager to set it. | The facility or the asset of the work has no coordinates to compare with. |
| `field_rule.place_outside` | 422 | You are too far away for this work. | The last measurement and its whole circle of accuracy are outside the radius. |
| `field_rule.place_required` | 422 | Confirm your place first. | There is no measurement for the condition, or it is older than 15 minutes. |
| `field_rule.place_uncertain` | 422 | Your place is not certain. Measure again or ask for a review. | The circle of accuracy crosses the border. A planner can accept the measurement. |
| `field_rule.position_time` | 422 | The measured place is too old or its time is wrong. Measure again. | A position is at most 5 minutes old and at most 1 minute ahead of the server. |
| `field_rule.signature_required` | 422 | Get the signature of the reporting person first. | The signature is evidence in the field, not a qualified electronic signature. |
| `field_rule.solution_too_short` | 422 | Describe the solution in more detail. | The solution has fewer characters than the rules of the type of work ask for. |
| `field_rule.sound_required` | 422 | Add a sound recording first. | The rules of the type of work ask for a recording. |
| `field_rule.unit_not_confirmed` | 422 | Confirm the unit that is asked for. | The unit of the measurement is not the unit of the rule. Units are not converted. |
| `field_rule.video_required` | 422 | Watch the video and declare it first. | The rules of the type of work ask for the declaration. Nothing proves that the video was watched. |
| `field_rule.wrong_group` | 422 | Your team or department may not do this work. | The rules of the type of work name the allowed groups. |
| `field_rule.wrong_person` | 422 | Another person is authorized for this. | The rules of the type of work name one person. |
| `inspection_round.missed` | 409 | Nobody began this round in time. Start a new one by hand. | The window of a round that was not begun is over. |
| `inspection_round.not_next` | 409 | Settle the checkpoints in their order. Load the round again. | An earlier checkpoint is not settled, or this one is. |
| `measurement.not_waiting` | 409 | This reading does not wait for a decision. Load the page again. | The reading counts already, or a planner decided about it before. |
| `measurement.out_of_use` | 409 | This measurement or its place is out of use. | The measurement, its asset or its location is not active. |
| `measurement.reading_differs` | 409 | A reading with this identifier was stored with another value or time. | The origin and the identifier name one reading of the meter or the measurement. The same value and time are answered with the stored reading. |
| `measurement.wrong_work` | 422 | This work does not belong to the measurement, or it is finished. | A reading names only open work that asked for a reading of this measurement. |
| `member.cannot_reopen` | 409 | This access cannot be opened again. Invite the person again. | The person has closed the account, or the personal data was cleared. |
| `message.too_many_connections` | 409 | Messages are open in too many windows. Close one of them. | A person has at most 8 live connections at once. |
| `message.too_many_files` | 422 | A message takes at most 10 files. | `errors.fileIds` holds it. |
| `message.too_many_mentions` | 422 | A message names at most 20 people. | `errors.mentions` holds it. |
| `message.wrong_file` | 422 | One of the files is not there any more. Add it again. | `errors.fileIds` holds it. The file was sent by somebody else, belongs to a message already, or went because nobody used it for a day. |
| `message.wrong_mention` | 422 | One of these people does not take part in this conversation. | `errors.mentions` holds it. Nobody names themselves. |
| `message.wrong_work` | 422 | This work does not exist, or you may not see it. | `errors.workOrderId` holds it. The answer does not say which of the two is true. |
| `meter.already_corrected` | 409 | This reading was corrected before. Load the page again. | The wrong line stays in the history, and only one line replaces it. Correct the newer line. |
| `meter.category_in_use` | 409 | A rule of a meter uses this category. Take another category for sensitive requests. | Everybody who sees an asset reads the rules of its meters, so a rule names no sensitive category. |
| `meter.counter_only` | 422 | This is possible only for a counter, not for a measured value. | A reset and a rule by use need a value that only rises, for example hours. |
| `meter.nothing_to_reset` | 409 | This meter has no reading yet. Enter the first reading. | The first reading says where a counter begins. |
| `meter.out_of_use` | 409 | This meter or its asset is out of use. | The meter or its asset is not active. |
| `meter.unit_mismatch` | 422 | This meter counts in another unit. Load the page again and check the value. | A value is never converted. The unit of a meter cannot change. |
| `meter.wrong_work` | 422 | This work does not belong to the meter, or it is finished. | A reading names only open work that a rule or a due reading of this meter made. |
| `phone.code_invalid` | 400 | This code is not valid any more. Enter the newest one, or ask for another. | The code is wrong, used, replaced by a newer one, older than 10 minutes, for another number, or was tried five times. The answer does not say which. |
| `phone.limit` | 409 | No more text messages can be sent for now. Try again tomorrow. | One number and one person get 5 messages in 24 hours, one organization causes `Sms__MostMessagesPerDay`. A guest sees it only for the own requests, and nobody learns in the profile that a number is full. |
| `phone.too_soon` | 409 | A message was sent a moment ago. Wait one minute before you ask for another. | 60 seconds pass between two messages. |
| `phone.unavailable` | 409 | This server sends no text messages. Ask its operator, or use an email address. | `Sms__Adapter` is off, which is the default. Everything else works. |
| `personal_data.already_requested` | 409 | You have already sent this request. Its state is in your profile. | One person has one open request of a kind in an organization, and one approved deletion. |
| `personal_data.closed` | 409 | This request was already decided. | A decision is made once. |
| `personal_data.own_request` | 403 | Another administrator has to decide your own request. | Nobody decides about the own data. |
| `work_order.dependency_circle` | 409 | This work would depend on itself. Choose other work. | Work would depend on itself, directly or over other work. |
| `work_order.dependent_open` | 422 | Work for another team is needed first and is not finished yet. | Required work for another team has to be closed, rejected or cancelled before the main work is delivered. |
| `work_order.has_main` | 409 | This work already belongs to other work. | Work has at most one main work, so that its costs count once. |
| `work_order.inspection_open` | 422 | The inspection of this work is still open. Hand it in first. | Work is delivered while an inspection of it is open. The inspection is handed in or cancelled first. |
| `work_type_grant.not_allowed` | 403 | Your access does not include this kind of work. | An administrator limited the person to other kinds (ADR-0054). Work of a hidden kind that is there already answers `not_found`. |
| `work_type_grant.own_limit` | 403 | Another administrator has to change your own limit. | Nobody narrows or lifts their own limit, also no administrator (ADR-0054). |
| `work_type.name_taken` | 409 | This name is already in use. | A name is unique among the types, also the inactive ones. |
| `work_type.needed` | 409 | Requests need this work type, so it stays active. | Every request starts with the type `service_request`. |
| `work_type.system` | 409 | The name of a built-in work type cannot be changed. | The translations name it. Add a type of your own instead. |
| `service_call.wrong_point` | 400 | This place is not on the map. Check the two numbers. | `errors.point` holds it. Latitude is from -90 to 90 and longitude from -180 to 180. |
| `sharing.already_sharing` | 409 | You already share your position. Stop it on the other device first. | A person has one open session. `POST /profile/location-sharing/stop` ends it from every device. |
| `sharing.consent_needed` | 409 | The rules for live positions have changed. Read them and agree before you go on. | The organization has published a new decision during the session. No position is stored until the person agrees. |
| `sharing.no_policy` | 409 | Your organization does not collect live positions. | Nobody has published a decision, or it was withdrawn. |
| `sharing.not_on_shift` | 409 | You can share your position only during your own shift. | The shift does not run now, the person is no member of it or no technician of the site, or is absent. |
| `sharing.not_sharing` | 409 | You do not share your position on this device. | There is no open session, it has ended by itself, or another sign-in has started it. |
| `sharing.outside_session` | 409 | This position does not belong to the time in which you share. It was not stored. | The position was measured before the start, before the end of the last break or of the last consent, or after the shift. |
| `sharing.paused` | 409 | You have a break. No position is stored. | The person has paused the session. `POST /profile/location-sharing/resume` ends the break. |
| `sharing.policy_changed` | 409 | The rules for live positions have changed. Read them again before you agree. | The number in the request is not the present decision of the organization. |
| `sharing.position_time` | 409 | The clock of this device is wrong. The position was not stored. | The position was measured more than one minute in the future. |
| `sharing.too_many_connections` | 409 | Too many live maps are open. Close one of them first. | A person has at most eight open streams in total, over messages and live positions. |
| `visit.already_planned` | 409 | This time already belongs to a visit. | A booking has one visit. |
| `visit.has_arrived` | 409 | This visit has already begun. It has to end first. | Nobody arrives twice at one visit. While somebody is there, the work is not moved, handed over, given to somebody else or postponed. The person finishes the visit, or a planner ends it with a reason. |
| `visit.has_finished` | 409 | This visit is already finished. | A finished visit does not change. More work needs another visit. |
| `visit.is_cancelled` | 409 | This visit was taken back. | The booked time was given back before the arrival. |
| `visit.is_closed` | 409 | Somebody else has ended this visit. | A planner ended it, or the person may not see the work any more. It does not change after that. |
| `visit.not_arrived` | 409 | Record the arrival first. | A visit ends only after the arrival. |
| `visit.too_early` | 409 | The day of this visit has not come yet. | Nobody arrives before the day of the booking, counted in the time zone of the site. |
| `visit.wrong_position` | 400 | This position cannot be right. Continue without it. | `errors.position` holds it. The point is not on the earth, or the accuracy is impossible. The visit goes on without a position. |
| `patrol.not_confirmed` | 409 | Scan the label of this point first. | The address of a round opens a point of a patrol without its label. |
| `patrol.only_left_out` | 422 | A point of a patrol can only be visited or left out. | A point of a patrol has no outcome "not applicable". Somebody visits it or leaves it out with a reason. |
| `patrol.wrong_place` | 422 | This is not the label of this point. Go to the place and scan its label. | The code is of another place, or of no label. A label that was replaced no longer counts. |
| `incident.own_review` | 409 | Another person has to review this incident, because you recorded or answered it. | Who recorded or answered an incident does not review it. |
| `incident.too_many_files` | 409 | An incident has at most 50 files. | An incident has at most 50 files. |
| `incident.wrong_state` | 409 | This step does not fit the state of the incident. Load it again. | An incident is answered and resolved while it is open, and reviewed after that. A closed one takes no more files. |
| `integration.busy` | 503 | Too many entries of this system have failed. Work through them first. | Too many entries of this outside system wait in the queue of errors. New ones are not taken until somebody repeats or dismisses some. `Retry-After` says when to try again. |
| `integration.cursor_ended` | 409 | This reading is over. Start a new one. | The cursor belongs to a reading that is over, or to another connection or dataset. Start a new reading. |
| `integration.expired` | 409 | The time of this connection is over. Give it a new key first. | The time of the connection is over, so no message goes to its system. A new key gives it a new end. |
| `integration.key_invalid` | 401 | This key opens nothing. | An outside system sent no key, a wrong one, one that ended or one that was withdrawn. The answer is always the same. |
| `integration.limit` | 429 | This key has sent too many requests. Try again in a minute. | One key sent more requests in this minute than allowed. `Retry-After` says when the next one can come. |
| `integration.no_adapter` | 409 | No system is set that can be asked for records. Ask the operator of this installation. | The operator has set no system that can be asked for records. |
| `integration.no_address` | 409 | This connection has no address for messages yet. | The connection has no address for messages, so there is nothing to test. |
| `integration.not_failed` | 409 | This entry is no longer in the queue of errors. | Only an entry or a delivery in the queue of errors is repeated or dismissed. |
| `integration.person_matched` | 409 | This number or this person is already matched in this system. Remove the other match first. | In one outside system a number means one person, and a person has one number. |
| `integration.revoked` | 409 | This connection was closed. Make a new one. | A closed connection does not change and gets no new key. |
| `integration.scope_missing` | 403 | This key is not allowed to do that. | The key of an outside system does not have the scope for this address. |
| `integration.source_failed` | 503 | The other system stopped answering. What already came is kept. Try again later. | The outside system stopped in the middle of its records. What came before stays, and a new run repeats nothing. |
| `integration.source_taken` | 409 | This system already has an open connection. Close it first. | An outside system has one open connection. |
| `integration.supplier_sites` | 409 | The supplier also serves sites that this connection does not cover. A connection for all its sites is needed. | A catalogue came for a supplier that also serves a site outside the connection. Its prices would count there too. Give the outside system a connection for all sites of the supplier. |
| `channel.counts_already` | 409 | This channel already counts for its meter. | Nothing has to change. |
| `channel.exists` | 409 | This channel is there already. Each source and each manual reading has one. | A sensor, named by its system and its key, is at one machine at a time, and a meter has one channel for readings by hand. Remove the sensor from the other machine first, and name the time from which it is at the new one. |
| `channel.no_sensor` | 409 | People read this meter by hand, so there is no sensor to remove. | Only a channel of a machine or a gateway has a sensor. |
| `channel.out_of_use` | 409 | This channel is out of use. Put it into use first. | Only a channel in use can be the one that counts for a meter. |
| `channel.range` | 422 | Choose at most 366 days, and at most 31 days for hours or for the energy use. | A longer range would read too many samples at once. |
| `channel.removed` | 409 | The sensor of this channel has left the machine. Add it again as a new channel. | Its samples stay with the machine of their time, so the channel is never used again. |
| `channel.unit_mismatch` | 422 | This unit does not fit the quantity and the unit of the meter. | Units are converted only inside one quantity. A counter takes no temperature, because degrees cannot be added up. |
| `ledger.no_adapter` | 409 | No ledger is set for this installation. Ask the operator. | The operator has set no ledger, so no cost leaves the product. |
| `ledger.no_connection` | 409 | No open connection may book costs in the ledger of this work. Open one first. | The connection of the line was closed, and its system has no other one with the scope for costs at the site. |
| `ledger.not_failed` | 409 | This line does not wait for a repetition. Load the list again. | Only a line that the ledger refused, or that got no answer, is sent again. |
| `ledger.other_ledger` | 409 | The costs of this work are already in another ledger. Send the rest there. | The lines of one work order go to one outside system. Otherwise its cost would stand in two ledgers. |
| `machine_alarm.ended` | 409 | This alarm is over already. | The end came from the machine or from another planner. |
| `machine_code.exists` | 409 | This code is in the table already. | A code that the machine sent before is there without a meaning. Change this one. |
| `machine_device.exists` | 409 | This machine is connected already. A key of an outside system names one machine. | Take the other one out of use first when the key belongs to another asset now. |
| `machine_event.nothing_to_review` | 409 | Nobody has to look at this message, or somebody did already. | Load the list again. |
| `security.handover_changed` | 409 | The open incidents changed meanwhile. Load the list again and look at it once more. | The receiver has to name exactly the incidents that are open now. One was recorded or closed meanwhile. |
| `security.handover_open` | 409 | A handover of this site already waits to be accepted. | One handover of a site waits at a time. |
| `security.handover_over` | 409 | This handover was already accepted or withdrawn. | An accepted or withdrawn handover never changes. |
| `visitor.left` | 409 | This visitor was already signed out. | A visitor leaves once. |
| `work_permit.already_active` | 409 | Another permit of this type is already started for this work. | Work has one started permit of a type at a time. |
| `work_permit.crew_unqualified` | 409 | Somebody of the crew may not do this work or misses a skill that it needs. | Everybody of the crew has to be a technician who may get the work, with every skill that the type asks for. |
| `work_permit.lifted_by_worker` | 409 | You said that this work needs no permit, so another person has to do it. | Who lifted the need for a permit never starts the work, also when they get it later. The assignment is allowed. |
| `work_permit.needed` | 409 | This work needs a valid work permit that is started. Open the work order to see what is missing. | Every way that starts work, its timer, a visit or an inspection asks for a started permit of each type that the work needs. `GET /work-orders/{id}/permits` says what is missing. |
| `work_permit.not_handed_back` | 409 | The place of a permit is not handed back yet. Hand it back first. | Work is not delivered or cancelled, and a renewal does not start at another place, while a crew answers for the first one. |
| `work_permit.outdated` | 409 | The work or the rules have changed since this permit was written. Change the draft or ask for a new permit. | The place, the asset, the kind, the category or the version of the type is not the one that the permit names. |
| `work_permit.outside_period` | 409 | The period of this permit has not begun or is over. | A permit is started inside its period. |
| `work_permit.own_decision` | 409 | Another person has to decide this, because you have a part in this work or its permit. | Applicant of a permit of the work, crew, assignee now or earlier, time on the work, and for the closing also whoever handed the place back. The role does not matter. |
| `work_permit.wrong_state` | 409 | This step does not fit the state of the permit. Load it again. | `PermitRules` names the steps of each state. |
| `work_permit_type.incomplete` | 409 | Write at least one risk, one precondition and one measure first. | A version has at least one risk, one precondition and one measure. |
| `work_permit_type.name_taken` | 409 | This name is already in use. | A name is unique in the organization. Capital letters make no difference. |
| `work_permit_type.not_published` | 409 | This type has no published version or is not in use. | Nobody could ask for the permit, so work is not made to need it. |
| `work_permit_type.required` | 409 | Work still needs this type. Take it out of the requirements first. | A kind of work, a category or a work order still needs the type. |
| `work_permit_type.system` | 409 | The name of this type is given and cannot change. | The name of a type of the system is translated by the client. |
| `condition_pilot.exists` | 409 | This comparison is there already, with the same data. | The same channel, period, method and data give the same result. Read the run that is there. |
| `condition_pilot.no_signal` | 409 | A comparison needs the values of a sensor. A counter and readings by hand have none. | Choose a channel of a machine or a gateway whose meter shows a measurement. |
| `failure_analysis.one_target` | 400 | Choose an asset or a category, not both. | An analysis belongs to one asset or to one class of assets. |
| `interval_proposal.already_open` | 409 | This plan has an open proposal. Decide about it first. | A plan has one open proposal at most. Reject one that is out of date. |
| `interval_proposal.decided` | 409 | This proposal is already decided. | A proposal is accepted or rejected once. Both stay in the list. |
| `interval_proposal.insufficient_data` | 409 | There is too little data for a proposal. | The present interval has to be in force for 180 days, and the asset needs three unplanned downtimes in that time. |
| `interval_proposal.no_change` | 409 | The present interval fits the failures. There is nothing to propose. | A step below a tenth of the interval is not proposed. |
| `production.overlaps` | 409 | Another record of this asset covers a part of this time. | Withdraw the other record first. Its amounts would count twice. |
