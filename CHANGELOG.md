# Changelog

## 0.13.2

- Decoupled web-reference modes from the cloud/local model routing switch. Offline-only now blocks cloud generation only; search behavior is controlled solely by Web Reference Off/Auto/Always.
- Added task-aware automatic output language: translation still uses opposite-language routing, while answer, explanation, summary, rewrite and chat follow the input language by default.
- Recognized relative-date news queries such as “昨天十条重点新闻”, added concrete date query variants, and expanded explicit ten-item requests to up to ten web sources.
- Added a real “final prompt” preview path covering Hy-MT2, global/model-specific additional prompts, task templates and provider protocol labels.
- Added prompt-template content and version to translation-cache identity so editing a prompt no longer reuses stale cached output.
- Made history retention and item limits physically rewrite the encrypted history file immediately, including at startup and after saving history settings.
- Wired the per-model “default thinking off” setting into workspace, chat, Responses, Chat Completions and Ollama execution; unsupported or default-off models disable the thinking selector.
- Added encrypted reasoning-content persistence and next-turn replay for compatible chat protocols.
- Made web-reference token accounting use the model context budget and post-retrieval context size.
- Added JSON corruption quarantine, bounded update manifests/downloads and runtime error metadata logs.
- Removed obsolete “含义” routes from user-facing route statistics.

## 0.13.1

- Allowed Hy-MT2 to be selected for general text tasks instead of hard-blocking it; saving now succeeds with an explicit quality warning based on real model behavior.
- Added a concise general-task prompt path for Hy-MT2 so it no longer echoes the transport envelope used by general models.
- Re-ran Hy-MT2 1.8B through the actual application summary route; it completed in about 1.87 seconds and returned a structured summary.
- Added visible web-reference status notifications for every search start, page extraction result, no-result case and automatic skip.
- Fixed workspace and chat web-reference controls not refreshing after changing the global routing mode from offline-only.
- Fixed local Ollama routes being incorrectly converted to offline-only internally, which had blocked web reference even when the UI showed automatic/online-first routing.

## 0.13.0

- Replaced the boolean web switch with Off/Auto/Always web-reference modes for workspace tasks, chat conversations and selection explanations.
- Added deterministic Auto mode that searches dynamic, current-information and explicit verification questions while skipping translation and ordinary text-processing tasks.
- Added query redaction, candidate URL safety checks, DNS/private-network blocking, page-content extraction, publication metadata, relevance filtering and source ranking.
- Added model-context-aware web evidence limits, real-source citation sanitization and appended source lists with retrieval status.
- Made chat web-reference selection conversation-local so it no longer changes the global chat route.
- Added safe migration from legacy boolean web flags to explicit Off/Always modes.
- Added a pluggable search-provider and page-fetcher boundary and real network verification of search plus page extraction.

## 0.12.2

- Changed simple and expert routing so every saved model appears in every model dropdown; task compatibility is validated on save with a model-specific error instead of hiding models.
- Allowed any configured model to be selected as fallback. A fallback is used only for tasks it supports, and selecting the same model as the primary is treated as no independent fallback.
- Ignored Windows Snipping Tool, ScreenClippingHost, ScreenSketch and common dedicated screenshot tools before selection-copy processing, preventing screenshot drags from triggering translation or touching the clipboard.
- Fixed the read-only `OfflinePackInfo.TypeDisplay` binding by making all related inline bindings explicitly OneWay.

## 0.12.1

- Replaced auto-selection character quotas with independent daily estimated-token quotas for automatic selection and the text workspace.
- Added pre-request token reservation, success-only accounting, refunds for failures/cache hits, and separate daily statistics for both workflows.
- Added clear network toggle pills with “已开启 / 已关闭 / 不可用” states and immediate status feedback.
- Added automatic chat titles based on the first question and supplied context, plus inline manual conversation renaming with Enter/Escape support.
- Removed the redundant “含义” action from the workspace, prompt picker, model-routing picker and selection toolbar while preserving legacy data compatibility.
- Replaced unclear workspace input-side icon buttons with explicit “重新生成” and “发送/停止” controls.

## 0.12.0

- Added direct text-document translation from the workspace for TXT, Markdown, JSON, CSV, logs, HTML, subtitles, common source-code files and DOCX paragraph text, with file-size and character guards.
- Added a startup preload selector for any enabled local Ollama model while retaining “follow current translation model” as the default.
- Split additional prompts into a shared all-general-models prompt, a Hy-MT2-specific prompt, and optional per-model additions selected from one scope dropdown.
- Added independent chat-history retention and conversation-count policies, cleanup on load/save, storage statistics, and an optional save switch that keeps existing records readable.
- Added single-item deletion for translation history and translation-cache entries.
- Added daily automatic-selection character and request counters to settings and diagnostics.
- Added optional web lookup to chat, text tasks and selection explanations using DuckDuckGo HTML results, with offline routing enforced before any network search. Live probing replaced the initial Bing RSS endpoint after it returned unrelated recommendations.
- Added configurable reasoning strength to workspace tasks and chat. It defaults to off and is emitted for supported Responses, GLM, Qwen and Ollama models.
- Added HTTPS update-manifest checks, release notes, package download progress, SHA256 verification, startup update notification and download-folder access.
- Disabled automatic updater redirects and revalidated every manual redirect as HTTPS (or loopback HTTP in development), preventing HTTPS-to-HTTP downgrade requests.
- Avoided rewriting an unchanged startup shortcut, preventing a roughly 30-second main-window startup delay; changed shortcuts are now written to a temporary file and atomically replaced.
- Normalized incompatible Ollama error payloads and added actionable messages for memory exhaustion, model-process crashes, missing models and malformed shortcut states.
- Added schema 8 migration and regression coverage for prompt scoping, file extraction, chat history retention, single-entry deletion, web-search caching/offline blocking, model-specific preload and update-hash rejection.

## 0.11.0

- Rebuilt the main window as a native WPF interface matching the approved HTML information architecture.
- Added the unified pages for text workspace, chat, API services, model routing, prompt center, selection actions, startup behavior, history and offline dictionary.
- Kept the approved task-first workspace, send-triggered chat transition and configurable selection toolbar in the native implementation.
- Removed the WebView2 runtime dependency from the application package.
- Made task routes the single execution source of truth, with legacy primary/translation mirrors normalized automatically on startup and save.
- Connected simple/expert routing, task output language and task tone to actual provider requests; added visible column labels to the expert route table.
- Added bounded network-only fallback for translation and standard/streaming chat, preventing quota errors from silently switching models and preventing recursive fallback calls.
- Completed missing UI entry points for global prompts, offline/routing mode, selection-toolbar enablement, excluded applications, middle-drag capture, history migration/policy, cache statistics/clearing and full chat-history clearing.
- Aligned task availability controls, Ollama runtime addresses, Hy-MT2 preload model/context, API model editing validation and friendly routed provider names with backend behavior.
- Added route-aware cache identities, local/free-model cache exclusions, long-text chunking for all translation providers, streaming interruption persistence and chat context-window preflight checks.
- Encrypted chat titles and migrated legacy plaintext titles on load.
- Replaced the text clipboard sentinel with a private clipboard format, added a one-time legacy `YiDaZi-<GUID>` residue migration, and verified selection capture restores the original clipboard content.
- Reworked middle-button area selection to resolve the active monitor, DPI and virtual-screen layout for every gesture, removed the startup DPI cache, and added runtime display-change handling.
- Ignored duplicate middle-button-down events while a drag is already active, preventing mouse drivers from resetting the selection origin on every movement.
- Preserved the maximum meaningful middle-drag rectangle when a touchpad or mouse driver returns the pointer to the origin before button-up, while keeping `Esc` as the explicit cancel action.
- Added a long-press middle-button mode that reuses the smooth interactive screenshot overlay; short middle clicks are replayed to the original application and remain usable.

## 0.10.0

- Added a unified API service, model profile, task route and prompt preset configuration layer.
- Migrated legacy cloud profiles, Tencent TMT, Microsoft Translator, Ollama, Qwen and Hy-MT2 into the new configuration with a settings backup.
- Added API service cards and an editor for OpenAI-compatible, Responses, Ollama, Tencent TMT and Microsoft Translator services.
- Added connection testing and model-list discovery for OpenAI-compatible APIs and Ollama.
- Added simple and expert task routing plus the prompt center with built-in Chinese presets and custom templates.
- Added meaning, grounded answer, and chat task modes with capability-aware model selection.
- Added an independent multi-turn chat workspace and encrypted chat history.
- Added streaming chat for OpenAI-compatible, Responses and Ollama models with cancellation support.
- Added send-triggered in-workbench chat that uses the current source and result as context.
- Added a compact selection chat composer that expands only after the first message is sent.
- Moved workbench task actions to the input footer so one click executes with the current output, prompt and tone settings.
- Added settings schema 5 migration repair so offline-only installations select a local primary model and retain versioned backups.
- Clarified cache behavior: enabled paid-provider requests are recorded, while the repeat-hit switch only controls reuse.
- Split translation/task, grounded-answer, and conversational prompt policies to prevent chat rules from conflicting.
- Added a dedicated startup page with optional Hy-MT2 preload, prompt preview/import/export, chat search/export and text-file context.
- Added configurable selection-toolbar actions and ordering, plus a compact chat input and one-click explanation on translation cards.

## 0.9.1

- Added settings switches for Windows startup registration and starting Ollama with the application.
- Migrated existing settings to schema 3 so both startup choices are persisted immediately.
- Added one bounded retry and diagnostic details when a local model returns an empty response.

## 0.9.0

- Split model responsibilities into the current translation model and the text-task model.
- Added a left-sidebar model switcher, cloud-model availability badge and text-task disable action.
- Added dynamic workspace subtitles, task-specific action labels and the model used before execution.
- Unified translation, polish, summarize, explain, rewrite and expand prompts through `GeneralTaskPromptBuilder`.
- Disabled local-model thinking by default for fast text tasks while keeping an explicit override.
- Moved additional instructions to global general-model and Hy-MT2-specific fields with automatic one-time migration.
- Removed duplicate AI-polish actions from the workspace, floating translation card and selection toolbar.
- Added shared persisted tone selection to the workspace and floating translation card.
- Added optional repeated-translation cache hits; local and free cloud models always skip cache substitution.
- Added middle-button drag screenshot translation with click replay for non-drag middle clicks.
- Added advanced-only history/cache paths and clearer local/cloud model status.

## 0.8.0

- Added a dedicated local Tencent Hy-MT2 translation provider with fast 1.8B and quality 7B profiles.
- Added Hy-MT2-specific official prompts, full language-name mapping, sampling parameters and context controls.
- Added safe automatic chunking for long Hy-MT2 translations while preserving source layout and Markdown boundaries.
- Added explicit local-only routing so choosing Hy-MT2 never silently calls a cloud provider.
- Added one-shot local model testing, model/profile status, diagnostics, and cache isolation by profile, prompt and context.
- Added a checksum-verified Ollama installation script for official ModelScope GGUF files.

## 0.7.5

- Fixed automatic language direction for predominantly English webpage selections containing an isolated Han character or hidden icon glyph.
- Changed mixed Chinese-English direction detection to use Han/Latin character proportions instead of treating any CJK character as proof that the whole passage is Chinese.
- Kept Japanese and Korean selections routed to Chinese output instead of English.
- Added regression coverage for GitHub card selections and mixed Chinese-English text.

## 0.7.4

- Wrapped source text in explicit task envelopes so conversational models treat it as data rather than a chat message.
- Added a concrete example preventing questions such as `怎么回事` from being answered instead of translated.
- Verified the real `example-chat-model` provider returns `What is going on?` for `怎么回事`.
- Added the prompt policy version to cache identities so old replies created by earlier prompts cannot be reused.

## 0.7.3

- Removed the separate editable display-name field; saved models are identified by model ID.
- Changed both model selectors to display the exact configured model ID.
- Allowed deleting the final saved model configuration and added an explicit empty state.

## 0.7.2

- Added an always-visible current-model switcher to the main sidebar.
- Added a direct shortcut from the sidebar to model and prompt management.
- Clarified that the saved-model dropdown selects a configuration while the adjacent name field only changes its display name.

## 0.7.1

- Added a `--background` startup mode that initializes tray controls and hotkeys without showing the main window.
- Added a portable shortcut installer for desktop and current-user startup entries.

## 0.7.0

- Added multiple encrypted AI API profiles with one-click switching, duplication and deletion.
- Added a strict anti-chat translation prompt so source questions and commands are translated instead of answered.
- Added a configurable additional prompt field while keeping the core translation guardrails mandatory.
- Added a per-profile fast-mode switch and changed its default to disable model thinking where supported.
- Serialized AI requests and added one bounded retry for HTTP 429 with `Retry-After` support.
- Included provider preset and profile identity in cache keys.

## 0.6.1

- Disabled thinking explicitly for Zhipu `glm-4.7-flash` Chat Completions requests to reduce translation latency.
- Kept other domestic-provider request formats, routing behavior and 429 handling unchanged.

## 0.6.0

- Added domestic large-model presets for Zhipu GLM, DeepSeek, Kimi and Alibaba Cloud Bailian Qwen.
- Added both Responses API and OpenAI-compatible Chat Completions protocol support.
- Added a "large model (current AI configuration)" choice for normal translation, avoiding hidden provider switches.
- Added a 120-second AI request timeout and protocol-aware connection tests.
- Included the AI API format in encrypted cache identities to prevent cross-protocol cache collisions.

## 0.5.5

- Added configurable translation-cache limits and retention, including unlimited entries and permanent retention.
- Changed the cache defaults to unlimited entries and permanent retention; lowering the limit now prunes immediately.
- Added cache state, entry count, file size and storage path to the history/storage page.
- Added a current-user registry data-root setting so settings, cache, offline packs and other application data can live on D drive while C drive keeps no business data.
- Added strict startup errors when the configured data drive is unavailable instead of silently falling back to another data set.
- Added a verified migration script that moves data rather than leaving duplicate source payloads.
- Updated the current-user uninstaller to resolve and preserve or purge the configured D-drive data root.

## 0.5.4

- Added clickable word nodes to the original text as well as the translation.
- Verified both original `Hello` and translated `translation` through real clickable rich-text nodes.

## 0.5.3

- Replaced the translated text box with selectable rich text containing one clickable node per segmented word.
- Removed pointer-to-character and caret-based word estimation entirely.
- Verified a real clickable translation node resolves `translation` through the installed ECDICT dictionary.

## 0.5.2

- Replaced unreliable pointer-to-character estimation with the TextBox caret index plus line-proximity validation.
- Added exact word highlight confirmation after a lookup.
- Verified end-to-end point-word lookup through a real FloatingTranslationWindow against the installed ECDICT database.

## 0.5.1

- Disabled nearest-text snapping during point-word hit testing.
- Added exact word-span selection so the queried word is visibly highlighted.
- Clarified that the offline English-Chinese dictionary is a lexical reference, not a context-aware AI explanation.

## 0.5.0

- Added a visible offline dictionary workspace with direct English word search.
- Added display of phonetic, part of speech, Chinese translation and English definition.
- Added offline pack status, entry count, inflection count and license information.
- Installed ECDICT 2026.10.31 in the current application data directory.

## 0.4.5

- Made offline-pack installation independent of directory rename permissions.
- Imported and activated the real ECDICT offline dictionary in the current installation.
- Point-word lookup now uses a preview pointer handler so read-only text controls cannot suppress clicks.

## 0.4.4

- Changed word lookup to a preview-level pointer handler so read-only text controls cannot swallow the click.
- Added command-line offline pack import for verified deployment and maintenance.
- Installed the generated ECDICT English-Chinese offline dictionary as the active local dictionary.

## 0.4.3

- Restored online-first as the default routing mode.
- Removed automatic persistence and activation of discovered Ollama models.
- Online-first mode no longer falls back to a local model on network failure.
- The current installation was migrated back to Tencent Cloud with no active local model.

## 0.4.2

- Added automatic discovery of locally installed Ollama models.
- Added one-click Ollama server startup and model refresh.
- Automatically selects and persists a Qwen-family model when no local model is configured.
- Verified real offline-only translation through qwen3.5:9b.

## 0.4.1

- Added automatic, online-first and offline-only request routing.
- Added an Ollama local-model provider for offline sentence and text tasks.
- Added network-failure fallback to the local model in automatic mode.
- Offline-only mode now blocks cloud translation and cloud AI calls.
- Added local model configuration and connection testing.

## 0.4.0

- Added an offline-pack manager with path traversal protection, size checks and SHA256 verification.
- Added the first real offline dictionary pack based on MIT-licensed ECDICT.
- Added exact-word and inflection lookup through an indexed SQLite database.
- Word lookup now prefers the local dictionary before any online provider.
- Added the offline-pack management UI and diagnostic status.

## 0.3.1

- Made the floating translation card draggable through native window movement.
- Added single-click word lookup in translated English and CJK text.
- Word lookup uses the fast translation provider and encrypted cache without writing history.
- Changed history-directory switching to strict move semantics with rollback on settings failure.

## 0.3.0

- Expanded the translation page into a text workbench with translate, polish, summarize, explain, rewrite and expand tasks.
- Added neutral, formal, academic, concise and conversational tone controls.
- Added a 24-hour encrypted local translation cache and cache clearing.
- Added provider connection tests for Microsoft, Tencent and AI services.
- Added a pinned translation-card mode.
- Added a branded application icon and Windows CI workflow.

## 0.2.1

- Added a current-user installer with Start Menu integration and uninstall registration.
- Added Windows PowerShell 5.1-compatible install and uninstall scripts.
- Added a compatibility diagnostics page for OS, display DPI, OCR, TTS and storage.
- Verified Windows 11 x64 with a 150% DPI display.

## 0.2.0

- Added a dedicated history and storage management page.
- Added custom history directory migration, default-path restoration and CSV export.
- Added a daily automatic-translation character limit and tray pause command.
- Added per-application exclusion from the mouse-selection toolbar.
- Enforced HTTPS for remote AI endpoints while allowing loopback HTTP development.
- Normalized unwanted spaces between OCR-recognized CJK characters.
- Fixed clipping in minimum-window layouts.

## 0.1.3

- Added an opt-in auto-translate mode for mouse selections.
- Added click-outside dismissal for the selection toolbar, translation card and quick-input window.
- Kept the manual action toolbar as the default to avoid unexpected API calls.

## 0.1.2

- Added a non-activating mouse-selection quick toolbar.
- Added Translate, AI polish, local read-aloud and Copy actions.
- Added duplicate suppression and edge-aware toolbar positioning.
- Added an opt-out setting for mouse-selection toolbar behavior.

## 0.1.1

- Added Tencent Cloud Machine Translation (TMT) support.
- Added TC3-HMAC-SHA256 request signing for Tencent Cloud.
- Added SecretId, SecretKey, Region and ProjectId configuration.
- Added fast-translation provider selection.
- Kept Microsoft Translator and Responses API AI translation support.

## 0.1.0

- Initial Windows desktop MVP.
- Added selected-text translation, screenshot OCR translation and quick input translation.
- Added DPAPI-protected credentials and encrypted local history.
