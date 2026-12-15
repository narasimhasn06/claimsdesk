# ClaimsDesk: Unit Test Case Document

| Item | Value |
|---|---|
| Document | 04 of 07 in `docs/` |
| Framework | xUnit (.NET 10), run with `dotnet test ClaimsDesk.slnx` |
| Projects | `tests/ClaimsDesk.Tests` (gateway, shared), `tests/ClaimsDesk.Claims.Tests`, `tests/ClaimsDesk.Documents.Tests`, `tests/ClaimsDesk.Notifications.Tests`, `tests/ClaimsDesk.Payments.Tests` |
| Database for tests | Postgres (all projects); the Claims tests also run on SQL Server 2022 and MySQL 8.4 in CI |
| Measured | 248 .NET tests pass in CI (each `InlineData` row counts as a test) |
| Related | [LLD](03-low-level-design.md), [System tests](05-system-test-cases.md) |

Every case below exists in the repository. The **Test** column is the method name, so a case can be found with a text search. "Type" is **U** (pure unit, no I/O), **I** (component/integration: in-memory host, real database or faked external service) or **E** (evaluation against the AI provider, needs an API key).

---

## 1. Gateway and shared library (`tests/ClaimsDesk.Tests`)

### 1.1 Gateway authentication: `GatewayAuthTests.cs` (I)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-GW-01 | `Health_is_public` | GET `/health` with no token | 200 |
| UT-GW-02 | `Protected_routes_need_a_token` | GET `/api/claims`, `/api/documents`, `/api/audit/verify`, `/api/auth/me` with no token | 401 for each (4 cases) |
| UT-GW-03 | `Viewer_login_returns_a_token_and_no_store_header` | Viewer e-mail and password | 200 with access token; `Cache-Control: no-store` |
| UT-GW-04 | `Biller_login_asks_for_mfa_instead_of_tokens` | Biller e-mail and password | 200 with `mfaToken`, no access token |
| UT-GW-05 | `Wrong_password_is_refused` | Correct e-mail, wrong password | 401 |
| UT-GW-06 | `Broken_json_gets_400_not_500` | Malformed JSON body to login | 400 ProblemDetails |
| UT-GW-07 | `Errors_carry_a_correlation_id` | Any failing request | Response has `X-Correlation-Id` |

### 1.2 Visitor address for rate limits: `ClientAddressTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-GW-08 | `Through_Vercel_the_Vercel_header_is_the_visitor_even_with_a_forged_forwarded_for` | `X-Vercel-Forwarded-For` + forged `X-Forwarded-For`, behind proxy | Vercel header value |
| UT-GW-09 | `Through_Vercel_rotating_servers_still_count_as_one_visitor` | Same Vercel header, different `CF-Connecting-IP` | Same key |
| UT-GW-10 | `Straight_to_Render_the_Cloudflare_header_is_the_visitor` | Only `CF-Connecting-IP` | Cloudflare header value |
| UT-GW-11 | `Without_proxies_the_headers_are_ignored` | Headers present, `behindProxy=false` | Connection address |
| UT-GW-12 | `Behind_proxies_without_the_headers_the_connection_is_used` | No headers, behind proxy | Connection address |

### 1.3 Status labels: `StatusTextTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-SH-01 | `Labels_match_the_web_app` | `InReview`, `PartiallyPaid`, `NeedsReview`, `Paid`, `SomethingNew` | "In review", "Partly paid", "Needs review", "Paid", "SomethingNew" (5 cases) |
| UT-SH-02 | `Null_gives_an_empty_label` | `null` | "" |

---

## 2. Claims service (`tests/ClaimsDesk.Claims.Tests`)

### 2.1 Encryption, status machine and claim validation: `ClaimsRulesTests.cs`

| ID | Test | Type | Input | Expected result |
|---|---|---|---|---|
| UT-CLM-01 | `Encrypt_then_decrypt_returns_the_original` | U | Plain text | Decrypt(Encrypt(x)) = x |
| UT-CLM-02 | `The_same_value_encrypts_differently_each_time` | U | Same text twice | Two different cipher texts (random nonce) |
| UT-CLM-03 | `Hash_is_stable_and_ignores_case_and_spaces` | U | "fake-123" vs " FAKE-123 " | Same hash |
| UT-CLM-04 | `A_tampered_value_is_rejected` | U | Cipher text with a changed byte | Decrypt throws |
| UT-CLM-05 | `Status_moves` | U | Submitted→InReview, InReview→Paid, Denied→InReview, Submitted→Paid, Paid→Denied | true, true, true, false, false (5 cases) |
| UT-CLM-06 | `A_good_claim_passes` | U | Valid create request | Valid |
| UT-CLM-07 | `Bad_cpt_codes_fail` | U | "9921", "992134", "ABCDE" | Invalid (3 cases) |
| UT-CLM-08 | `Bad_icd_codes_fail` | U | "E119", "11.9", "E11." | Invalid (3 cases) |
| UT-CLM-09 | `A_future_date_of_service_fails` | U | DOS = tomorrow | Invalid, "Date of service can't be in the future." |
| UT-CLM-10 | `A_claim_without_lines_fails` | U | Empty lines | Invalid |

### 2.2 Denial codes: `DenialCodeTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-CLM-11 | `Different_wordings_of_one_code_give_the_same_code` | "CO-16 Missing information", "CO-16", "co 16", " PR-1 Deductible", "CO-50 Not medically necessary" | CO-16, CO-16, CO-16, PR-1, CO-50 (5 cases) |
| UT-CLM-12 | `A_reason_without_a_code_falls_back_to_its_first_word` | Reason with no code | First word, upper case |

### 2.3 Denial report grouping: `DenialRulesTests.cs` (U)

| ID | Test | Expected result |
|---|---|---|
| UT-RPT-01 | `Wordings_of_one_code_are_one_group_with_the_commonest_wording` | One group per code, labelled with the most common wording |
| UT-RPT-02 | `Only_denials_inside_the_range_count_and_both_ends_are_included` | Denials on `from` and `to` count; outside do not |
| UT-RPT-03 | `Blank_reasons_are_ignored` | Blank reasons not counted |
| UT-RPT-04 | `Biggest_group_first_and_ties_by_code` | Sorted by count desc, then code |
| UT-RPT-05 | `A_group_lists_at_most_ten_claims_in_claim_number_order_but_counts_them_all` | ≤ 10 claims listed, sorted by number; count is the full total |

### 2.4 Patient balance: `PatientBalanceTests.cs` (U)

| ID | Test | Status, allowed, insurer paid, patient paid | Expected balance |
|---|---|---|---|
| UT-CLM-13 | `Patient_payment_clears_the_balance` | Paid, 100, 80, 20 | 0 |
| UT-CLM-14 | `A_partial_patient_payment_leaves_the_rest` | Paid, 100, 80, 5 | 15 |
| UT-CLM-15 | `Overpaying_never_goes_negative` | Paid, 100, 80, 30 | 0 |
| UT-CLM-16 | `A_claim_still_in_review_has_no_balance` | InReview, 100, –, 10 | null |
| UT-CLM-17 | `Allowed_minus_paid` | PartiallyPaid, 120, 75, 0 | 45 |
| UT-CLM-18 | `Fully_paid_owes_nothing` | Paid, 120, 120, 0 | 0 |
| UT-CLM-19 | `Overpaid_never_goes_negative` | Paid, 100, 130, 0 | 0 |
| UT-CLM-20 | `Denied_has_no_balance` | Denied | null |
| UT-CLM-21 | `Unknown_allowed_amount_has_no_balance` | Paid, null, 50 | null |

### 2.5 Reconciliation and collections: `ReportRulesTests.cs` (U)

| ID | Test | Expected result |
|---|---|---|
| UT-RPT-06 | `A_fully_collected_claim_is_settled` | State "Settled", difference 0 |
| UT-RPT-07 | `A_claim_where_the_patient_still_owes_says_so` | State "Patient owes", open balance shown |
| UT-RPT-08 | `Overpaying_is_flagged_for_a_look` | State "Check" |
| UT-RPT-09 | `A_paid_claim_without_an_allowed_amount_is_flagged` | State "Check" |
| UT-RPT-10 | `Denied_and_pending_claims_collect_nothing` | Insurer paid 0; states Denied / Pending |
| UT-RPT-11 | `Totals_add_up` | Totals equal the sums of the rows; checks counted |
| UT-RPT-12 | `Money_lands_on_its_day_and_empty_days_are_zero` | One row per day; insurer vs patient split; empty days 0 |
| UT-RPT-13 | `Money_outside_the_window_is_ignored` | Items before/after the window excluded |

### 2.6 Report range, Excel and PDF: `ReportExportTests.cs` (U)

| ID | Test | Expected result |
|---|---|---|
| UT-RPT-14 | `A_range_that_ends_before_it_starts_is_refused` | "'to' can't be before 'from'." |
| UT-RPT-15 | `One_day_and_one_year_are_fine_but_more_is_refused` | 1 day OK, 366-day span OK, longer refused |
| UT-RPT-16 | `Days_counts_both_ends` | 1–7 Dec = 7 days |
| UT-RPT-17 | `The_workbook_has_four_sheets_and_one_row_per_claim` | Sheets Summary, Claims, Collections, Denials; one claim row each |
| UT-RPT-18 | `The_summary_sheet_carries_the_totals` | Totals on Summary match the data |
| UT-RPT-19 | `An_empty_range_still_makes_a_workbook` | Valid .xlsx |
| UT-RPT-20 | `The_pdf_is_a_pdf` | Bytes start with `%PDF-` |
| UT-RPT-21 | `An_empty_range_still_makes_a_pdf` | Valid PDF |
| UT-RPT-22 | `A_year_of_days_and_a_long_table_still_make_a_pdf` | Valid PDF without layout errors |

### 2.7 Weekly report endpoint: `WeeklyReportEndpointTests.cs` (I)

| ID | Test | Expected result |
|---|---|---|
| UT-RPT-23 | `No_key_or_a_wrong_key_gets_401` | 401 |
| UT-RPT-24 | `With_the_key_the_report_comes_as_a_pdf_or_a_workbook` | `format=pdf` → application/pdf; `xlsx` → spreadsheet |
| UT-RPT-25 | `An_unknown_format_gets_400` | 400 |
| UT-RPT-26 | `The_signed_in_export_is_not_open_to_anyone` | `/api/claims/reports/export` without a token → 401 |

### 2.8 Internal payment endpoints: `InternalPaymentEndpointTests.cs` (I)

| ID | Test | Expected result |
|---|---|---|
| UT-PAY-01 | `No_secret_or_a_wrong_secret_gets_401` | 401 |
| UT-PAY-02 | `Balance_is_allowed_minus_insurer_paid` | `balanceDue` = allowed − paid |
| UT-PAY-03 | `A_payment_is_applied_once_and_a_replay_changes_nothing` | First `applied=true`; replay `applied=false`; balance unchanged |
| UT-PAY-04 | `A_non_positive_amount_gets_400` | 400 |
| UT-PAY-05 | `An_unknown_claim_gets_404` | 404 |
| UT-PAY-06 | `The_list_of_applied_payments_needs_the_secret` | 401 without secret; list with it |

### 2.9 Database portability: `DatabasePortabilityTests.cs` (I)

| ID | Test | Expected result |
|---|---|---|
| UT-DB-01 | `Postgres_migrations_are_up_to_date` | No pending model changes |
| UT-DB-02 | `SqlServer_migrations_are_up_to_date` | No pending model changes |
| UT-DB-03 | `MySql_migrations_are_up_to_date` | No pending model changes |
| UT-DB-04 | `MySql_view_sql_has_no_schema_and_no_double_quotes` | View SQL valid for MySQL |
| UT-DB-05 | `The_audit_hash_chain_still_verifies` | `AuditChain.VerifyAsync` ok on the provider |
| UT-DB-06 | `The_claims_view_has_one_row_per_claim_and_no_patient_columns` | Row count = claims; no PHI columns |
| UT-DB-07 | `Every_reporting_view_can_be_read` | All views query without error |
| UT-DB-08 | `Two_saves_of_the_same_claim_the_second_gets_a_conflict` | Second save throws a concurrency exception |

---

## 3. Documents and AI service (`tests/ClaimsDesk.Documents.Tests`)

### 3.1 File type and extraction checks: `DocumentRulesTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-DOC-01 | `Pdf_png_and_jpeg_are_recognised_by_their_first_bytes` | `%PDF-`, PNG and JPEG signatures | application/pdf, image/png, image/jpeg |
| UT-DOC-02 | `Other_files_are_refused_whatever_their_name` | "MZ", "&lt;html&gt;", "not a pdf" | null (3 cases) |
| UT-DOC-03 | `A_clean_claim_has_no_review_reasons` | Consistent claim, high confidence | No reasons |
| UT-DOC-04 | `Totals_that_dont_add_up_go_to_review` | Lines ≠ billed | Reason "The lines add up to … but the billed total says …" |
| UT-DOC-05 | `A_denied_claim_showing_a_payment_goes_to_review` | Denied with paid > 0 | "Status is Denied but a payment is shown." |
| UT-DOC-06 | `Hidden_instructions_go_to_review` | `suspiciousInstructions=true` | "The document contains text that tries to instruct the AI." |
| UT-DOC-07 | `A_bad_icd_code_goes_to_review` | Invalid ICD | "Line 1: ICD-10 codes are missing or invalid." |
| UT-DOC-08 | `Low_confidence_goes_to_review` | One field below 0.85 | "Low AI confidence on <field>." |
| UT-DOC-09 | `Without_a_threshold_confidence_is_ignored` | Low confidence, threshold null | No reasons |

### 3.2 Extraction evaluation: `ExtractionEval.cs` (E)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-DOC-10 | `Evaluation_set` | 15 documents in `tests/eval/docs` (13 PDF, 2 PNG) against `expected.json` | Field accuracy and routing accuracy reported in `tests/eval/results.md` (measured 180/180 fields, 15/15 routing, median 1.8 s). Skipped without an AI key. |

### 3.3 Assistant policy: `Assistant/AssistantPolicyTests.cs` (U)

| ID | Test | Expected result |
|---|---|---|
| UT-AST-01 | `A_grounded_answer_is_shown` | Outcome Answered, text unchanged |
| UT-AST-02 | `No_tool_call_means_the_canonical_refusal_whatever_the_model_said` | Outcome Refused, fixed refusal text |
| UT-AST-03 | `A_model_refusal_is_replaced_by_the_exact_text` | Refusal text normalised |
| UT-AST-04 | `A_claim_number_no_tool_returned_is_not_shown` | Outcome Unverified |
| UT-AST-05 | `An_empty_answer_after_a_lookup_is_unverified` | Outcome Unverified |
| UT-AST-06 | `A_blank_question_is_rejected` | null and " " → message (2 cases) |
| UT-AST-07 | `A_long_question_is_rejected_and_a_normal_one_is_not` | 501 chars rejected; normal accepted |
| UT-AST-08 | `Clean_removes_control_characters_and_truncates` | Control chars removed; cut to max |
| UT-AST-09 | `Claim_numbers_are_found_in_any_case_and_deduplicated` | "clm-2026-00012" found once, upper case |

### 3.4 Assistant limits: `Assistant/AssistantLimitsTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-AST-10 | `Only_the_demo_account_counts_as_demo` | demo e-mail, " DEMO@SummitBilling.test ", viewer e-mail, null | true, true, false, false (4 cases) |
| UT-AST-11 | `The_demo_account_gets_the_smaller_daily_cap` | Demo 20, user 40 | Demo 20; others 40 |
| UT-AST-12 | `An_empty_demo_email_turns_the_demo_rules_off` | `DemoEmail=""` | Nobody is demo |

### 3.5 Assistant service: `Assistant/AssistantServiceTests.cs` (I, fake chat client and fake claims reader)

| ID | Test | Expected result |
|---|---|---|
| UT-AST-13 | `A_grounded_answer_comes_back_with_citations_and_the_tool_used` | Answered; citations hold the claim id and number; tool name listed |
| UT-AST-14 | `A_claim_number_the_model_invents_is_never_shown` | Unverified text shown instead |
| UT-AST-15 | `An_answer_with_no_lookup_is_refused` | Refused |
| UT-AST-16 | `Patient_identity_diagnoses_and_staff_notes_never_reach_the_model` | Messages sent to the model contain no names, ICD codes or notes |
| UT-AST-17 | `An_unknown_status_is_rejected_before_any_claims_call` | Tool returns an error; reader not called |
| UT-AST-18 | `The_payer_name_is_resolved_and_only_ten_rows_are_asked_for` | Payer id in query; `pageSize=10` |
| UT-AST-19 | `A_provider_failure_becomes_unavailable_and_leaks_nothing` | Outcome Unavailable; standard text, no exception detail |
| UT-AST-20 | `Earlier_messages_are_sent_but_at_most_the_configured_number` | At most `HistoryMessages` history items |
| UT-AST-21 | `The_reader_refuses_any_path_outside_claims_and_payers` | `api/auth/users`, `api/claims/../auth/users`, `api/claims//x`, `api/claims/%2e%2e/auth`, `admin` all refused (5 cases) |

### 3.6 Assistant evaluation: `Assistant/AssistantEval.cs` (E)

| ID | Test | Expected result |
|---|---|---|
| UT-AST-22 | `Ten_questions_are_answered_correctly_and_five_off_topic_ones_are_refused` | 10/10 grounded answers and 5/5 refusals (measured 15/15, see `tests/eval/assistant-results.md`). Skipped without an AI key. |

---

## 4. Notifications service (`tests/ClaimsDesk.Notifications.Tests`)

### 4.1 Alert rules: `AlertRulesTests.cs` and `AlertThrottleTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-NTF-01 | `Errors_that_differ_only_in_numbers_or_ids_share_a_key` | "Claim 41 failed" / "Claim 977 failed"; GUIDs | Same key |
| UT-NTF-02 | `Different_services_or_messages_get_different_keys` | Different service or text | Different keys |
| UT-NTF-03 | `Only_the_first_line_and_a_limited_length_count` | Multi-line, long message | First line, ≤ 120 chars |
| UT-NTF-04 | `Throttle_blocks_inside_the_window_and_allows_after_it` | Throttle 15 min; last sent never / 14 min / 15 min / 3 h ago | Not / throttled / not / not |
| UT-NTF-05 | `Failed_send_2_minutes_ago_does_not_throttle` | History: Failed 2 min ago | Not throttled (both files) |
| UT-NTF-06 | `Sent_email_2_minutes_ago_does_throttle` | History: Sent 2 min ago | Throttled (both files) |
| UT-NTF-07 | `Queue_alert_needs_more_than_the_limit` | (5,5), (6,5), (0,0), (1,0) | false, true, false, true |
| UT-NTF-08 | `Email_validation` | "admin@example.com", " admin@example.com ", "no-at-sign", "Name &lt;a@b.com&gt;", "", null | true, false, false, false, false, false |
| UT-NTF-09 | `Request_summary_lines_are_recognised` | `HTTP "GET" ... responded 500`, exception text | true, false |
| UT-NTF-10 | `Hours_read_naturally` | 1, 4 | "1 hour", "4 hours" |

### 4.2 Quiet hours: `QuietHoursTests.cs` (U)

| ID | Test | Input (UTC hour, window) | Expected result |
|---|---|---|---|
| UT-NTF-11 | `No_quiet_hours_means_send_now` | 12:00, none | null (send now) |
| UT-NTF-12 | `Equal_start_and_end_mean_no_quiet_hours` | 12:00, 9–9 | null |
| UT-NTF-13 | `Outside_a_window_that_wraps_midnight_sends_now` | 12:00, 21–8 | null |
| UT-NTF-14 | `The_end_hour_itself_is_allowed` | 08:00, 21–8 | null |
| UT-NTF-15 | `The_start_hour_itself_is_quiet` | 21:00, 21–8 | Release next day 08:00 |
| UT-NTF-16 | `Late_evening_waits_until_next_morning` | 22:00, 21–8 | Next day 08:00 |
| UT-NTF-17 | `Small_hours_wait_until_the_same_morning` | 03:00, 21–8 | Same day 08:00 |
| UT-NTF-18 | `A_window_inside_one_day_releases_at_its_end` | 13:00, 12–14 | 14:00 |
| UT-NTF-19 | `A_window_inside_one_day_is_open_afterwards` | 15:00, 12–14 | null |
| UT-NTF-20 | `The_patients_time_zone_decides` | 22:00 UTC, 21–8, Asia/Kolkata / America/New_York | Release 02:30 UTC next day (08:00 Kolkata) / send now (17:00 in New York) |
| UT-NTF-21 | `A_blank_zone_means_UTC` | 22:00, 21–8, zone "" | Next day 08:00 UTC |
| UT-NTF-22 | `Zone_validation` | Asia/Kolkata, America/New_York, "", null, Mars/Base | true, true, true, true, false |

### 4.3 SMS rules: `SmsRulesTests.cs` (U)

| ID | Test | Input | Expected result |
|---|---|---|---|
| UT-NTF-23 | `Phone_validation` | +919876543210, +14155550123, 9876543210, +0123, "", null | true, true, false, false, false, false |
| UT-NTF-24 | `Stop_words_are_recognised` | STOP, stop, " Stop ", UNSUBSCRIBE | true (4 cases) |
| UT-NTF-25 | `Other_text_is_not_stop` | "stopping", "please stop", null | false (3 cases) |
| UT-NTF-26 | `Start_words_are_recognised` | START, yes, " Unstop " | true (3 cases) |
| UT-NTF-27 | `Partly_paid_message_shows_last_four_and_amount` | PartiallyPaid, balance | Text has last 4 and `$x.xx` |
| UT-NTF-28 | `Large_amounts_use_thousands_separators` | 1234.5 | `$1,234.50` |
| UT-NTF-29 | `Paid_with_nothing_owed_says_so` | Paid, 0 | "…was paid in full. You owe nothing." |
| UT-NTF-30 | `Paid_with_a_balance_shows_it` | Paid, 20 | "…You owe $20.00…" |
| UT-NTF-31 | `Denied_message_has_no_amount` | Denied | No amount in text |
| UT-NTF-32 | `Unknown_kind_renders_nothing` | "Surprise" | null |
| UT-NTF-33 | `The_whatsapp_prefix_is_removed` | 4 address forms | Plain E.164 number |
| UT-NTF-34 | `The_whatsapp_prefix_is_added_once` | Already prefixed | Single `whatsapp:` prefix |
| UT-NTF-35 | `Payment_link_text_has_the_last_four_the_amount_and_the_url` | PaymentLink | Text with last 4, amount, URL |
| UT-NTF-36 | `Payment_link_without_a_url_renders_nothing` | No URL | null |
| UT-NTF-37 | `Pay_url_safety` | https URL, http URL, `javascript:`, "", null | true, false, false, false, false |
| UT-NTF-38 | `A_300_character_pay_url_is_refused` | 300-char https URL | false |

### 4.4 Message service: `MessageServiceTests.cs` (I, real Postgres, fake channels)

| ID | Test | Expected result |
|---|---|---|
| UT-MSG-01 | `Paid_claim_sends_once` | One message, status sent |
| UT-MSG-02 | `The_same_event_twice_sends_once` | Second event ignored (unique key) |
| UT-MSG-03 | `Opted_out_contact_is_skipped_and_never_texted` | Row skipped "opted-out"; channel not called |
| UT-MSG-04 | `Patient_with_no_contact_is_skipped` | Row skipped "no-contact" |
| UT-MSG-05 | `A_failing_channel_stores_failed_with_the_code` | Status failed with provider error code |
| UT-MSG-06 | `Other_statuses_send_nothing_and_store_nothing` | Submitted/InReview events produce no row |
| UT-MSG-07 | `A_whatsapp_patient_gets_whatsapp_and_not_sms` | WhatsApp channel used |
| UT-MSG-08 | `Quiet_hours_defer_the_message_and_keep_its_text` | Status deferred, SendAfter set, Body kept |
| UT-MSG-09 | `A_deferred_message_waits_while_the_window_is_open` | `SendDueAsync` leaves it deferred |
| UT-MSG-10 | `A_deferred_message_is_sent_when_the_window_ends` | Sent; Body cleared |
| UT-MSG-11 | `A_patient_who_opts_out_while_waiting_gets_nothing` | Skipped "opted-out" |
| UT-MSG-12 | `Quiet_hours_use_the_patients_time_zone` | Deferred per local time |

---

## 5. Payments service (`tests/ClaimsDesk.Payments.Tests`)

### 5.1 Payment service: `PaymentRulesTests.cs` (I, real Postgres, fake Razorpay, Claims and notifier)

| ID | Test | Expected result |
|---|---|---|
| UT-PAY-07 | `Amount_comes_from_claims_never_from_the_caller` | Link amount = Claims balance |
| UT-PAY-08 | `No_balance_is_refused_without_calling_razorpay` | `no-balance`; Razorpay not called |
| UT-PAY-09 | `Unknown_claim_is_refused_without_calling_razorpay` | `claim-not-found` |
| UT-PAY-10 | `Below_the_minimum_is_refused_without_calling_razorpay` | `below-minimum` |
| UT-PAY-11 | `Unsupported_currency_is_refused_without_calling_razorpay` | `currency-not-supported` |
| UT-PAY-12 | `An_open_link_for_the_same_balance_is_reused` | Same link, `reused=true` |
| UT-PAY-13 | `A_provider_failure_marks_the_link_error_and_sends_no_message` | Link status error; notifier not called |
| UT-PAY-14 | `A_paid_webhook_applies_once` | Applied; payment row; link paid; Claims called once |
| UT-PAY-15 | `The_same_event_id_twice_applies_once` | Second → Duplicate |
| UT-PAY-16 | `A_new_event_id_with_the_same_payment_id_applies_once` | Second → Duplicate |
| UT-PAY-17 | `When_claims_refuses_nothing_is_saved_so_a_retry_works` | Exception; no event/payment saved; retry succeeds |
| UT-PAY-18 | `A_wrong_currency_is_not_applied` | CurrencyMismatch |
| UT-PAY-19 | `A_wrong_amount_is_not_applied` | AmountMismatch |
| UT-PAY-20 | `An_unknown_link_is_not_applied` | UnknownLink |
| UT-PAY-21 | `Cancelled_then_expired_stays_cancelled` | Status cancelled |
| UT-PAY-22 | `A_paid_link_stays_paid_when_it_later_expires` | Status paid |
| UT-PAY-23 | `The_thank_you_status_follows_the_webhook` | created → paid with payment id and signature |
| UT-PAY-24 | `A_receipt_opens_only_with_its_own_signature` | Right sig → receipt; wrong → null |
| UT-PAY-25 | `The_ledger_check_flags_a_payment_the_claim_never_received` | Difference "missing in Claims" |

### 5.2 Receipts and ledger: `ReceiptAndLedgerTests.cs` (U)

| ID | Test | Expected result |
|---|---|---|
| UT-PAY-26 | `The_receipt_number_comes_from_the_payment_id` | Stable receipt number |
| UT-PAY-27 | `A_signature_made_here_verifies` | Verify true |
| UT-PAY-28 | `A_wrong_signature_another_payment_or_another_key_is_refused` | Verify false |
| UT-PAY-29 | `Without_a_key_there_are_no_receipt_links` | No signature without a key |
| UT-PAY-30 | `Identical_ledgers_have_no_differences` | Empty differences |
| UT-PAY-31 | `A_payment_the_claim_never_received_is_missing_in_claims` | One difference |
| UT-PAY-32 | `A_payment_only_the_claim_has_is_missing_in_payments` | One difference |
| UT-PAY-33 | `Another_amount_or_another_claim_is_a_difference` | Differences listed |

---

## 6. Gaps and recommended additions

These rules are covered by end-to-end or manual system tests today, not by unit tests. Adding them is recommended:

| ID | Area | Suggested unit test |
|---|---|---|
| UT-NEW-01 | Gateway | Refresh token reuse revokes every session; refresh keeps the original 8-hour end |
| UT-NEW-02 | Gateway | MFA step token expires after 5 minutes |
| UT-NEW-03 | Claims | `ChangeStatus` rejects allowed > billed and denial without reason; claim numbers continue per year |
| UT-NEW-04 | Claims | `ImportClaim` is idempotent by `SourceDocumentId` and refuses a payer mismatch |
| UT-NEW-05 | Documents | Duplicate SHA-256 returns 409; daily document limit returns 429; file integrity mismatch returns 500 |
| UT-NEW-06 | Documents | Scanned PDF (< 40 chars of text) goes to review without an AI call |
| UT-NEW-07 | Notifications | Twilio status never moves backwards; STOP/START flip `OptedOut` |
| UT-NEW-08 | Notifications | Support report refuses non-PNG and > 5 MB screenshots |
| UT-NEW-09 | Web | `ChangeStatus` transition table matches `ClaimRules` (shared fixture) |

## 7. How to run

```bash
# Database tests are skipped unless TEST_DB holds a connection string to an empty test database.
export TEST_DB="Host=localhost;Port=5433;Database=claimsdesk_test;Username=...;Password=..."
dotnet test ClaimsDesk.slnx                                   # all projects on Postgres
dotnet test tests/ClaimsDesk.Claims.Tests                     # Claims only

# Claims on SQL Server or MySQL (see compose.sqlserver.yaml / compose.mysql.yaml)
TEST_DB_PROVIDER=SqlServer TEST_DB="Server=127.0.0.1,1433;..." dotnet test tests/ClaimsDesk.Claims.Tests
TEST_DB_PROVIDER=MySql     TEST_DB="Server=127.0.0.1;Port=3306;..." dotnet test tests/ClaimsDesk.Claims.Tests
```
The two evaluation tests (UT-DOC-10, UT-AST-22) call the AI provider and are skipped unless `AI__ApiKey` is set (optionally `AI__Endpoint`, `AI__Model`).
