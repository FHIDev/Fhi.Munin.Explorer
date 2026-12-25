using System.Globalization;
using Fhi.Munin.Explorer.Contracts;
namespace Fhi.Munin.Explorer.Blazor;

/// <remarks>
/// <para>
/// Lifted out of <see cref="VariableSearch"/> so a second explorer can share it. Kelda, the
/// kildeutforsker, ships from this same package and needs these strings; while this was a private
/// nested type it could not reach them, and the alternative was a second copy that would have
/// drifted from this one the first time either was edited.
/// </para>
/// <para>
/// Members are grouped by the surface they word rather than appended, so <c>No</c> and <c>En</c>
/// pass every argument BY NAME: neighbours share a type, and a positional site one line out of
/// step compiles and ships the wrong string under the right name.
/// </para>
/// </remarks>
/// <summary>
/// Self-contained translations. Deliberately not IStringLocalizer — see <see cref="VariableSearch.Language"/>.
/// </summary>
internal sealed record Texts(
    string Title,
    string SearchLabel,
    string SearchPlaceholder,
    string SearchButton,
    string Loading,
    string ListsLoading,
    string RetryLists,
    string RetryListsName,
    string FiltersLoading,
    // The status line while a press's facets are fetched; a press made meanwhile is applied after it (Fhi.Metadata-7v7ki).
    string FiltersUpdating,
    // A datatype cell before the names arrive with the facet counts, in place of the bare code.
    string DataTypeLoading,
    string Error,

    // The 429 answer, which is a different thing from the API being unreachable and has to read
    // as one: the catalogue is up, and it is this reader — or, on a shared address, this whole
    // site — that has asked too often. One string for every call that can be throttled, because
    // the cause and the remedy are the same whichever request the limiter refused. No number and
    // no countdown: Retry-After is read and carried on the exception for a host that logs it, and
    // never shown. Decision Robin 2026-08-26.
    string RateLimitError,
    // What the failure box says while the retry it offered is running. The box stays and only its
    // words change: the button inside must not leave under the focus of whoever just pressed it,
    // and a box that empties itself for a few seconds reads as a control with nothing to do.
    string Retrying,

    // The button beside a failure, so the reader has a way forward and not only a sentence.
    // Named for what it retries rather than "Prøv igjen": the search and the counts report into
    // one alert region, so both buttons can be on screen at once and have to be told apart.
    string RetrySearch,
    // A link by code whose lookup failed, on either explorer (Fhi.Metadata-l9l2n.258).
    string LinkLookupError,
    string RetryLinkLookup,
    string NotSpecified,
    // A detail fact the catalogue holds nothing for, drawn muted beside the facts it does hold.
    // Not NotSpecified: that word stands in for a name or a cell, this one answers a field.
    string NoValue,
    string SortDefault,
    // The first column's header. Runa calls it Navn; helsedata calls the same column
    // Variabel. Runa decides what the component says.
    // The panel's two tabs and the groups inside the first, named as Runa names them.
    // "still running" — a period with no end date.
    // The way out of the kilde view, back to the list of variables.
    string BackToVariables,

    // The other way out of the same view: back to the list, narrowed to what the reader was
    // just looking at. Worded as what happens to the list rather than as where the button
    // goes, because "Tilbake til variabler" beside it already claims the plain destination
    // and two buttons that both only name a destination read as the same button twice.
    string ShowKildeVariables,
    string ShowDatasamlingVariables,
    string ShowDelkildeVariables,
    string ShowVariabelgruppeVariables,
    string ViewDatasamlingKilde,
    string ViewVariables,
    string Ongoing,

    // Runa's own words for two fields we had named differently. The trail through the
    // catalogue is a Kildesti, not a Datakilde: it is the path, not the source. And the
    // period in the panel is the Dataperiode — "Periode" alone could be any period.
    string FieldKildePath,
    string FieldDataPeriod,

    // The kildesti's last step for a variable that sits in several datasamlinger: a step is one
    // place, so it counts them and the list beside the trail names every one. Its own text rather
    // than DatasamlingerLoaded, whose identical words are a live region's and free to drift.
    Func<int, string> DatasamlingCountCrumb,

    string TabData,
    // The drawer's second tab, «Detaljer» as ADO 121586 names it.
    string TabDetails,
    // The results table's last column, spoken only: the open row's panel sits in it (Fhi.Metadata-mhqx0.19).
    string ColumnPanel,
    // The newest SisteOppdaterteAarssett across the variable's statistics rows.
    string FieldLatestYearSet,

    // The page's own two tabs, worded as Runa words them (explorer.tabs.search_results,
    // explorer.tabs.variable_list). Spelled out rather than reusing Title, because the panel's
    // TabData/TabDetails above are on screen at the same time and the two pairs must read apart.
    string TabSearchResults,
    string TabVariableList,
    string GroupPlacement,
    string ColumnVariable,
    // The column picker: Runa's own name for the control ("Kolonner", where helsedata's button
    // says "Vis kolonner"). Runa decides what the component says; helsedata decides what it looks like.
    string Columns,
    string FieldDataType,
    string FieldStatus,
    string FieldCode,
    string FieldSource,
    string FieldDataCollection,
    string FieldVariableGroup,
    string FieldDescription,
    // The Data tab's kodeverk section: a link the API resolved no name for says so instead of
    // letting the reference impersonate the name.
    string KodeverkUnnamed,
    // The whole Data tab when neither section has anything, since each section on its own draws
    // nothing then.
    string NoKodeverkOrStatistics,
    string ShowCodes,
    string HideCodes,
    // The control on an unnamed kildekodeverk whose codes do not all fit inline. Runa's wording
    // and Runa's count, so the two clients do not describe the same list differently — and it
    // opens the list "Vis koder" opens rather than a second one.
    Func<int, string> ShowAllCodes,
    string CodesLoading,
    string CodesError,
    string NoCodes,
    Func<int, string> CodesTooMany,
    string ColumnCodeValue,
    string ColumnCodeName,
    string ColumnValidFrom,
    string ColumnValidTo,
    // The detail panel. Its labels are the card's own words wherever it names the same thing —
    // Datakilde, Variabelgruppe — so opening a row renames nothing.
    string DetailLoading,
    string DetailError,
    string DetailMissing,
    string Kildekodeverk,
    // The owner panel (kilde, delkilde, datasamling), one level in from the variable's own. Where it names
    // something the card or the facets already name — Datakilde, Datasamling, Beskrivelse,
    // Dataperiode, Type datakilde — it borrows their words rather than minting a synonym, so moving
    // inwards renames nothing. What is here is what only the owners have.
    string ShowKilde,
    string HideKilde,
    string ShowDelkilde,
    string HideDelkilde,
    string ShowDatasamling,
    string HideDatasamling,
    string KildeLoading,
    string DatasamlingLoading,
    string DelkildeLoading,
    string KildeError,
    string DatasamlingError,
    string DelkildeError,
    string KildeMissing,
    string DatasamlingMissing,
    string DelkildeMissing,
    string FieldLegalBasis,
    string FieldDataController,
    // «Søk om tilgang» on the kilde page (KildeAccess). {0} and {1} are the catalogue's words, set apart
    // with their own language; each sentence is one string so a translation can move them.
    string AccessViaHelsedata,
    string AccessViaHelsedataFrom,
    string AccessApply,
    string AccessGuidePersonal,
    string AccessGuideAnonymous,
    string AccessDirect,
    string AccessDirectByEmail,
    string AccessDirectWebsite,
    string AccessApplyToRegistry,
    string AccessSendEmail,
    string AccessOpenData,
    string AccessSeeOpenData,
    string AccessOpenDataNoLink,
    string AccessOpenDataHomepage,
    string FieldDataProcessor,
    string FieldPlaces,
    string FieldPersonIdentification,
    string HeroPersonIdentification,
    string FieldValidity,
    string FieldInclusionCriteria,
    // The datasamling page's rows for the public kilde fields it inherits, and the caption naming where each came from.
    string FieldWebsite,
    string FieldDataControllerOrgNumber,
    string FieldDataControllerHerId,
    string FieldDataSourceHerId,
    string InheritedFromKilde,
    string InheritedFromDelkilde,
    // The kind of statistics a datasamling keeps, as a row rather than only in the heading over
    // them. The value behind it goes through StatisticsTypeLabel, so the row and the heading it
    // sits under cannot spell one fact two ways.
    string FieldStatisticsType,
    string FieldFrequency,
    string FieldCountingUnit,
    string FieldVariableCount,
    string FieldDataCollections,

    // The contents nav over the detail views' sections. Its own string rather than a reuse of
    // HeadingDataCollections and friends: it names the nav, not a section, and Runa calls the
    // column Innhold.
    string HeadingContents,

    // The eyebrow over a detail page's title, naming what kind of thing the page is about. Their
    // own strings rather than a reuse of FieldDataCollection, whose identical Norwegian word is a
    // fact list's label and free to be reworded without the page's kind changing.
    string EyebrowDatasamling,
    string EyebrowDelkilde,
    string FieldNameOtherLanguage,
    string FieldDescriptionOtherLanguage,
    string EyebrowVariable,
    string EyebrowInstrument,

    // The instrument surfaces. A refusal by the rate limiter says RateLimitError instead, as every
    // other fetch here does; AllVariablesInInstrument is its own member rather than
    // AllVariablesInDatasamling reused, for the reason HeadingVariables gives.
    string FieldInstruments,
    string InstrumentLoading,
    string InstrumentMissing,
    string InstrumentError,
    Func<int, string> AllVariablesInInstrument,

    // The breadcrumb landmark's name. Not HierarchyTrail, which names the filter trail over the
    // results: that one narrows a list and this one leaves the page, and a reader hearing the same
    // words for both has no way to tell which landmark they are in.
    string TrailLabel,

    // Headings and fields the kilde view needs, which the variable panel has no use for.
    string HeadingMetadata,
    string HeadingAccess,
    string HeadingAboutDatasamling,
    string HeadingSourceInformation,
    string HeadingStatistics,
    string FieldLastUpdated,
    // Not ColumnEstablished, which is the founding year the import file states — see the note
    // there. This one is Munin's own row timestamp, the twin of FieldLastUpdated, and is worded
    // "i katalogen" for the same reason that one is.
    string FieldCreatedInMunin,
    string FieldTotalVariables,
    // The catch-all section's own prose. Its HEADING is not here: that one is the catalogue's, out
    // of groupTranslations, so a curator renaming the section renames what a reader sees and these
    // stay as they are. One lead per surface because the sentence names the thing it is about.
    string CompleteRecordLeadKilde,
    string CompleteRecordLeadDatasamling,
    string CompleteRecordLeadDelkilde,
    string CompleteRecordLeadVariable,
    string CompleteRecordSummary,
    string HeadingDataCollections,
    string DataCollectionsPeriodCaption,
    string FieldName,
    string VariableCountSuffix,

    // The variable detail view: its own fact blocks, and the statistics table's columns.
    string FieldKildeName,
    string FieldKildeShortName,
    string FieldVariableGroups,
    string FieldYear,
    string FieldMinimum,
    string FieldMaximum,
    string FieldMean,
    string FieldStandardDeviation,
    string StatisticsYearly,
    string StatisticsAccumulated,
    // The nine Frekvens values of the national specification, in its order: codes 1 to 9.
    string FrequencyLessThanYearly,
    string FrequencyYearly,
    string FrequencyHalfYearly,
    string FrequencyEveryFourMonths,
    string FrequencyQuarterly,
    string FrequencyMonthly,
    string FrequencyWeekly,
    string FrequencyDaily,
    string FrequencyMoreThanDaily,
    // The categorical frequency table, which reports how a coded variable's values are distributed.
    // ColumnLastUpdated is not FieldLastUpdated: that one says when Munin's record changed, this
    // one heads the year set an accumulated statistic was last computed over.
    string ColumnCategory,
    string ColumnShareOfValid,
    string ColumnCount,
    string ColumnLastUpdated,
    Func<double, string> ShareOfValid,
    Func<string?, string> FrequencyCaption,
    // The row drawer's Data tab (Fhi.Metadata-9mxmw): coverage, the per-code bars and the figures.
    // The two suppression notes are the catalogue's own marker text, from Munin's
    // ExplorerAvsloringskontroll.cs, rather than a sentence of ours about disclosure control.
    Func<long, string> CaseCount,
    string CoverageValid,
    Func<string, string> CoverageMissing,
    Func<int, string> CoverageShare,
    Func<string, string, int, string> CoverageBarLabel,
    string FigureMinimum,
    string FigureMedian,
    string FigureMaximum,
    string FigureMean,
    string SuppressedCategories,
    string SuppressedDescriptiveStatistics,
    Func<string, string> StatisticsFromOlderYearSet,
    string ShowWholeVariable,
    // The row's name button, named for its variable for ExpandDatasamlinger's reason. (Fhi.Metadata-35w0p.78)
    Func<string, string> ExpandVariableDetail,
    Func<string, string> CollapseVariableDetail,
    // The heading over a collapsed row's save button: helsedata's own word for its action column.
    string ColumnActions,
    // The open panel's save action, in both of its states. One control, two words: the button says
    // what pressing it does, not what the variable currently is.
    string SaveToList,
    string RemoveFromList,
    string SavingToList,
    string RemovingFromList,
    string SavingAllResults,
    // The list made for a reader who saves before they have made one themselves.
    string FirstListName,
    // Said in the row, beside the button that failed - the rest of the results are unaffected.
    string SaveError,
    // Said in the row when the save answers 401/403 despite the host's own claim that the reader
    // is signed in — a different sentence from SaveError, because retrying this one cannot work.
    string SignInRequiredError,
    // «Lagre disse variablene» over the results: the button, its state once done, the confirmation a
    // large result asks for, the refusal past the API's cap, and the notice each saved row shows.
    string SaveAllResults,
    string SavedAllResults,
    Func<int, string> ConfirmSaveAll,
    string ConfirmSaveAllYes,
    string ConfirmSaveAllNo,
    Func<int, string> SaveAllTooMany,
    Func<int?, string, string> SavedAllStatus,
    Func<string, string> SavedInList,
    string NothingToSave,
    // The saved-list view: its heading, the picker, the create form, and what it says when
    // there is nothing to show yet.
    string MyListsHeading,
    string ChooseList,
    string NewListName,
    string CreateList,
    string NoListsYet,
    string EmptyListHint,
    string GoToSearch,
    string EmptyList,
    string RemoveFromThisList,
    string ListLoadError,
    // The one control that opens the create form, worded as helsedata's variabellister page words
    // its own. The act rather than the field it reveals: "Navn på ny liste" is the label inside,
    // and a button repeating it would name the same field twice.
    string AddNewList,
    string NewListNamePlaceholder,
    string CreatingList,
    string CancelNameForm,
    string ListCreated,
    // Said after a rename, a copy and a delete of a saved list, the way ListCreated is (WCAG 4.1.3, Fhi.Metadata-mhqx0.23).
    Func<string, string> ListRenamed,
    Func<string, string> ListCopied,
    Func<string, string> ListDeleted,
    // Said after «Fjern», since the focused button leaves with its row (WCAG 4.1.3, Fhi.Metadata-mhqx0.15).
    Func<string, string> RemovedFromList,
    string ListRowsLoading,
    // The saved-list tab's own filter panel, where the search facets are hidden. Only the empty
    // case earns a string of its own: the panel's title and the Kilde heading are FiltersTitle and
    // FieldSource, the same words for the same things the search panel uses.
    string NoKilderInList,
    // Said in place of EmptyList when the reader has narrowed to a kilde nothing survived. A list
    // of 247 is not empty because one filter matched none of it.
    string NoVariablesForTheseKilder,
    // (count) — "3 variabler", my/lists' own variableCount, for every list and not only the one on
    // screen. Assembled here for the reason KildeCount is: the singular is this language's business
    // and not C#'s.
    Func<int, string> ListVariableCount,
    // The searchable list picker (Fhi.Metadata-9huq2.52).
    string ListPickerSearch,
    string ListPickerSort,
    string ListPickerSortName,
    string ListPickerSortCreated,
    string ListPickerLists,
    string ListPickerRecent,
    string ListPickerAllByName,
    string ListPickerAllByCreated,
    Func<string, string> ListPickerCreated,
    string ListPickerImported,
    Func<int, bool, string> ListPickerCount,
    Func<int, int, string> ListPickerMatches,
    string ListPickerNoMatch,
    string ListPickerFound,
    // (variables, rows) — "2 variabler (3 rader)", for a list with more rows than variables because
    // one variable is in it from several datasamlinger. (Fhi.Metadata-t7kx8)
    Func<int, int, string> ListVariablesInRows,
    // (day) — "Sist endret: 7. sep. 2026". The day and never a clock time: this renders inside a
    // Blazor Server circuit, so the hour would be the server's rather than the reader's.
    Func<string, string> ListLastModified,
    // (count) — "fra 3 datakilder", the distinct kilder the whole list draws from. Off the
    // membership walk rather than my/lists, so the surface saying it waits for that walk.
    Func<int, string> ListKildeCount,
    // "Ønskede data" — what the reader wants of a variable: codes picked, then an optional note; it
    // names the column and the opened row's group. The length refusal has a sentence of its own: the
    // API names the ceiling, so the reader can be told what to shorten to.
    string FieldDesiredData,
    string DesiredDataError,
    // The saved list's two coverage columns, worded as Kelda's share columns are: Kodeverk stays
    // untranslated, Statistikk does not. A cell with no answer says NotSpecified.
    string FieldKodeverk,
    string FieldStatistics,
    string FlagYes,
    string FlagNo,
    // (maxLength) — "Andre ønsker til dataene kan ikke overstige 500 tegn."; the field alone, without the picker, says
    // "Ønskede data kan ikke overstige 500 tegn." and carries the hint below.
    Func<int, string> DesiredDataTooLong,
    Func<int, string> DesiredDataFieldTooLong,
    string DesiredDataHint,
    // The free text beside the picked codes, in the opened row and the list's column; and the "Mine notater" tab.
    string DesiredDataNote,
    string TabNotes,
    string NotesLabel,
    // (maxLength) — the API's refusal of notes that are too long.
    Func<int, string> NotesTooLong,
    string NotesError,
    // The speech bubble after a list row's name when the reader has saved notes on it, said in words (ADO 118719).
    string HasNotesMark,
    // After a list's count in the picker when it holds variables that have ended (ADO 118720).
    string EndedVariablesMark,
    // The ended variables' own section above an own list's table, with its pager, and what the table says when only they are left.
    string EndedSectionIntro,
    string EndedPagination,
    string EmptyExceptEnded,
    string NoVariablesForTheseKilderExceptEnded,
    string EndedLoadError,
    // Renaming and deleting the list on screen. The deletion is confirmed first: a list can have
    // taken a long time to build, and neither the API nor this view offers an undo.
    string RenameListName,
    // The button that reveals the rename field, and the one inside it that writes the name. Two
    // strings because they are two controls: with one word on both, a reader hears the same
    // button twice and cannot tell the disclosure from the thing it discloses.
    string RenameList,
    string SaveListName,
    string SavingListName,
    string DeleteList,
    string ConfirmDeleteList,
    string ConfirmDeleteYes,
    string ConfirmDeleteNo,
    string ListActionError,
    // Shared by sharing, copying and emptying: the reason an empty list refuses them, and why a
    // name cannot be given to a new list.
    string ListIsEmpty,
    string ListNameRequired,
    string ListNameTooLong,
    string ListNameTaken,
    // Sharing a list as a code, and opening one somebody shared (Fhi.Metadata-ntpbd.1). Anyone with the
    // code can read it until the list is deleted, 90 days at most, which is why the validity is said beside it.
    string ShareList,
    string ShareCodeLabel,
    string ShareLinkLabel,
    string ShareByEmail,
    // (whether a link is shown) — under the list's mailto, pointing at the fields above it (Fhi.Metadata-eeuey.4.34).
    Func<bool, string> ShareByEmailHint,
    // (list name) — the e-mail's subject line.
    Func<string, string> ShareMailSubject,
    // (code, link or null) — the e-mail's body.
    Func<string, string?, string> ShareMailBody,
    string ShareValidity,
    // What the API's snapshot of a saved list carries: the reader's chosen values, never their text or notes.
    string ShareContents,
    // The browser list's code is tied to no list, and the API has no call that takes one back.
    string BrowserShareValidity,
    string ShareError,
    // Sharing one variable out of an opened list row (ADO 121586).
    string ShareVariable,
    string CopyVariableLink,
    string VariableLinkCopied,
    string VariableLinkNotCopied,
    string VariableLinkLabel,
    string SendVariableByEmail,
    // Under the mailto link, which opens nothing for a reader with no mail program (Fhi.Metadata-eeuey.4.33).
    string SendByEmailHint,
    // (variable name) — the e-mail's subject line.
    Func<string, string> ShareVariableMailSubject,
    // (variable name, link) — the e-mail's body.
    Func<string, string, string> ShareVariableMailBody,
    string OpenSharedList,
    string SharedListCodeLabel,
    string OpenSharedListSubmit,
    string SharedListEyebrow,
    string SaveSharedList,
    string SaveSharedListName,
    string SaveSharedListLeavesValues,
    string SaveSharedListSubmit,
    string CloseSharedList,
    // A list menu shown as a bottom sheet on a phone (Fhi.Metadata-mhqx0.8).
    string CloseMenu,
    // Text, not a login control, for the reason SignInForVariableLists gives.
    string SignInToSaveSharedList,
    // (code) — an unknown, expired or malformed code.
    Func<string, string> SharedListNotFound,
    string SharedListError,
    // Copying a list and emptying one (Fhi.Metadata-ntpbd.2). A copy carries the variables and not
    // the annotations, which the copy's own disclosure says; emptying is confirmed as deleting is.
    string CopyList,
    string CopyListName,
    string CopyListSubmit,
    // (list name) — what the copy's name field starts as.
    Func<string, string> DefaultCopyName,
    string CopyListLeavesDesiredData,
    string CopyIncomplete,
    // (copy's name) — the same, when the reader has moved to another list and the copy is not below.
    Func<string, string> CopyIncompleteElsewhere,
    string EmptyListAction,
    // The fold that holds the actions on the list beyond creating one and downloading it.
    string MoreActions,
    string ConfirmEmptyList,
    string ConfirmEmptyYes,
    string ConfirmEmptyNo,
    // Shown for an entry whose variable is no longer in the catalogue - retracted, unpublished,
    // or not yet projected. The row stays so the paging totals keep meaning what they say.
    string VariableNoLongerAvailable,
    // Nedlasting av listen. Formatvalget er to knapper, ikke en nedtrekksliste: det er to
    // valg, og en liste med to elementer er et klikk mer for det samme.
    string DownloadList,
    // A menu row reads the format; the file type stands small at its end, as helsedata's own rows carry a detail.
    string DownloadXlsx,
    string DownloadCsv,
    string DownloadXlsxHint,
    string DownloadCsvHint,
    string IncludeKodeverk,
    string DownloadError,
    // While a file is being made: on the fold's own button, on the pressed format, and when it has been handed over.
    string Downloading,
    string DownloadingXlsx,
    string DownloadingCsv,
    string DownloadDone,
    // Nedlasting av hele søkeresultatet, ikke en liste. Advarselen teller treff, som summen over gjør.
    string DownloadSelection,
    Func<int, string> DownloadSelectionLarge,
    string HeadingKodeverk,

    // The version history in the whole-variable view.
    string HeadingVersionHistory,
    string VersionUnnamed,
    string VersionCurrent,
    string VersionActive,
    string VersionHistorical,
    string FieldValidFrom,
    string FieldValidTo,
    // Prose for the identification level, which the API reports as a raw token the same way
    // kildetype is. A token missing from this falls back to what the API sent.
    IReadOnlyDictionary<string, string> PersonIdentificationNames,

    // Names for the languages a multilingual field is shown in. Only the two the page itself has:
    // the catalogue's bags are open, and a tag with no name here is shown as the tag.
    IReadOnlyDictionary<string, string> LanguageNames,
    // The filter panel. FieldSource and FieldVariableGroup name two of the facets as well as two
    // of the card fields — deliberately the same word for the same thing in both places.
    string FiltersTitle,
    string ClearFilters,
    // The row of chips over the results. ClearFilters is reused rather than given a shorter twin:
    // both clear the same state, and two wordings for one press is drift. (value) is the remove
    // control's whole name, because "Fjern" repeated down a row says nothing about which filter.
    string ActiveFiltersTitle,
    Func<string, string> RemoveFilter,
    // A chip whose value says nothing on its own names its facet first: the catch-all's yes/no
    // questions, and the dataperiode's two ends. Chips from the other facets are the value alone,
    // which is the word the panel's own checkbox carries. (Fhi.Metadata-l9l2n.68)
    Func<string, string, string> FilterInFacet,
    // Avansert søk (Fhi.Metadata-ipok2.2). Field and operator names are keyed by the API's tokens; a token
    // with no name here is shown as itself, so a field the API adds later still reads.
    string AdvancedSearch,
    Func<int, string> AdvancedSearchCount,
    string AdvancedSearchAllMustHold,
    string AdvancedSearchUnavailable,
    Func<int, string> ConditionLegend,
    string ConditionField,
    string ConditionOperator,
    string ConditionValue,
    string ConditionFrom,
    string ConditionTo,
    string AddCondition,
    Func<int, string> RemoveCondition,
    string ResetConditions,
    string ShowConditionHits,
    string EditAdvancedSearch,
    string ConditionDateInvalid,
    string ConditionRangeInvalid,
    // (field, operator, value) as a chip reads; the value is already quoted, joined or ranged.
    Func<string, string, string, string> ConditionText,
    Func<string, string> QuotedConditionValue,
    IReadOnlyDictionary<string, string> ConditionFieldNames,
    IReadOnlyDictionary<string, string> ConditionOperatorNames,
    // The MeSH condition's term picker (Fhi.Metadata-ipok2.16).
    string MeshSearchLabel,
    string MeshSearchHint,
    string MeshSearchButton,
    string MeshSearchTooShort,
    Func<int, string> MeshSearchHits,
    Func<int, string> MeshSearchCut,
    string MeshSearching,
    string MeshPickNone,
    string MeshSearchFailed,
    string MeshTermsLegend,
    Func<int, string> MeshTermLimit,
    Func<int, string> MeshTooManyTerms,
    string MeshAttribution,
    // The panel's toolbar. Four presses that change how the tree is drawn and narrow nothing, so
    // none of them is named for a filter. (Fhi.Metadata-wcbxi)
    string ExpandAllFacets,
    string CollapseAllFacets,
    string LevelLines,
    string NodeIcons,
    // The heading over the words for those glyphs, listed under the facets. Its own member rather
    // than NodeIcons reused: that one names the switch that draws the pictures, and a legend
    // wearing the same word would read as a second control for it. (Fhi.Metadata-zllxt)
    string IconLegend,
    // A branch of the source tree opens and shuts on a control of its own, beside the checkbox and
    // never part of it: expanding narrows nothing. Named after the node, because "Vis" repeated
    // down a tree says nothing about which branch it opens. (Fhi.Metadata-adog5)
    string ExpandBranch,
    string CollapseBranch,
    // What the panel's live region says after a fold press. The press is otherwise silent.
    string FacetsExpanded,
    string FacetsCollapsed,
    string FilterError,
    string RetryFilters,
    string FacetKildeType,
    string FacetFilter,
    string FacetDataType,
    string FacetHelsefagligKodeverk,
    string FacetAdministrativtKodeverk,
    string FacetInstrument,
    string FacetOther,
    string HasKildekodeverk,
    string IncludeHistorical,
    string NoVariabelgrupper,
    // The hierarchy trail over the results. FieldSource, FieldDataCollection and
    // FieldVariableGroup name three of its four levels already — the same word for the same thing
    // as in the facets and the columns — so only the delkilde needs one of its own, and it is
    // needed as the step's own fallback label rather than as a facet: the panel nests delkilder
    // under their kilde instead of giving them a facet to head.
    string FieldDelkilde,
    string HierarchyTrail,
    // Prose for kildetype tokens that are not names, such as the enum name. Datatypes have no
    // such table: the API names them. See AGENTS.md, "The API names a datatype, not this package".
    IReadOnlyDictionary<string, string> KildeTypeNames,
    // The badge a kilde row wears in the facet tree. Biobank alone: prøvesamling is an EHDS
    // datakategori rather than a kildetype the API can send, checked against runa on 2026-09-15.
    // Membership is the badge's whole meaning, so a kildetype this does not name wears none.
    IReadOnlyDictionary<string, string> KildeTypeBadges,
    string Ascending,
    string Descending,
    string Pagination,
    string SkipToPagination,
    string Previous,
    string Next,
    // The buttons' accessible names. Longer than the words on them because "Forrige" on its own
    // does not say forrige what — and each one starts with the visible text, so a speech-input
    // user saying what they can see still hits the button (WCAG 2.5.3).
    string PreviousLabel,
    string NextLabel,
    // The size control's visible label, which is also its accessible name: it is one <select>
    // named once by a <label for>, so "10" no longer has to say what ten there are of.
    string VariablesPerPage,
    // (page) — "Gå til side 4", on every numbered button but the one in force.
    Func<int, string> GoToPageLabel,
    // (page) — "Viser side 4", on the one in force. Its own sentence rather than the one above
    // with a flag, because it says something different in kind: where you already are, not where
    // pressing would take you.
    Func<int, string> CurrentPageLabel,
    // (from, to, total, search, filters, field, direction) — the whole result sentence. The
    // ordering clause is part of it rather than appended by the caller, so a language whose
    // grammar puts the ordering first can say it that way instead of inheriting Norwegian's
    // clause order. The filter count is in it for the same reason the ordering is: with the
    // facets collapsed, the sentence is the only place that says the list is narrowed at all.
    Func<int, int, int, string?, int, string, string, string> ResultSummary,
    // (text, others) — a trail step standing for more than one selected value on its level, e.g.
    // "Dødsårsaksregisteret (+2)". Assembled here rather than in C# because where the count goes,
    // and whether a language writes it as a suffix at all, is that language's business.
    Func<string, int, string> CrumbMore,
    // (text) — a trail step's accessible name. It starts with the step's visible text so a
    // speech-input user saying what they can see still hits the control (WCAG 2.5.3), and it says
    // narrowing rather than removing, because the chip row is what removes. (Fhi.Metadata-oj286)
    Func<string, string> CrumbLabel,
    // (search, filters, historicalHidden) — the empty state. It names the filters because matching
    // nothing *with three of them on* is a different thing to be told than matching nothing at all,
    // and offers the historical toggle only while it is off. (Fhi.Metadata-rkjlx)
    Func<string?, int, bool, string> NoResults,

    // Kelda, the kildeutforsker, which ships from this package beside Runa. The wording is read
    // off Munin's own Kelda rather than translated afresh, so the two UIs name the same thing the
    // same way — down to "Kildetype" for a column whose facet on the variable page helsedata calls
    // "Type datakilde". Where Kelda names something the strings above already name — Navn, Status,
    // Dataansvarlig, Databehandler, Datasamlinger, Søk — the existing one is reused rather than
    // duplicated under a second name that could drift from it.
    string KildeTitle,
    string KildeSearchLabel,
    string KildeSearchPlaceholder,
    string KildeListLoading,
    string KildeListError,
    string RetryKildeList,
    string NoKilder,
    // The way out of an opened kilde, back to the list.
    string BackToKilder,
    // And the way out of an opened datasamling, which is one step rather than two: the reader
    // arrived from the kilde and the kilde is what they were reading.
    string BackToKilde,
    // The status column's two values. A kilde that is no longer collecting data is kept for
    // historical reference rather than removed, so this says which it is rather than hiding one.
    string StatusActive,
    string StatusPassive,
    string ColumnKildetype,
    // ...VariableCount rather than ...Variables, though the column is headed "Variabler": every
    // member of this record is a string, so a name one letter from ColumnVariable above — the
    // variable list's first column, "Navn" — would swap for it silently and put "Navn" over a
    // column of numbers. The counts elsewhere in this file say so in their names for the same
    // reason: FieldTotalVariables, FieldVariableCount, VariableCountSuffix.
    string ColumnVariableCount,
    // The founding year the import file states, which Kelda heads "Opprettet" and translates
    // "Established". Named for the year and not for the word, because the word also names
    // KildeSummary.Created — Munin's own row timestamp, and Kelda's Importert, not this column,
    // and FieldCreatedInMunin on a detail page.
    string ColumnEstablished,
    string ColumnDelkildeCount,
    // The dates ColumnEstablished warns about: Imported is KildeSummary.Created, Munin's own row, and
    // SourceUpdated the kilde's SistOppdatert from its import file — not KildeSummary.LastUpdated,
    // the row timestamp FieldLastUpdated labels "i katalogen". Kelda: "Importert", "Sist endret".
    string ColumnImported,
    string ColumnSourceUpdated,
    // The kilde table's two coverage columns; kodeverk stays Norwegian in English as the domain term
    // it is. The last is what a screen reader says for the dash where a kilde has nothing to measure.
    string ColumnKodeverkShare,
    string ColumnStatisticsShare,
    string ShareNotMeasured,
    // The kilde table's expand control. The label carries the kilde's name because "Vis
    // datasamlinger" repeated down a column says nothing about which row (Fhi.Metadata-mq24y).
    Func<string, string> ExpandDatasamlinger,
    Func<string, string> CollapseDatasamlinger,
    string ColumnExpand,
    Func<string, string> DatasamlingerFor,
    Func<int, string> DatasamlingerLoaded,
    string NoDatasamlinger,
    // The way onward out of an opened drawer, carrying the kilde's name for ExpandDatasamlinger's
    // reason: every open row ends in one of these. Not ExploreVariables below — that one acts on
    // the ticked set, this one on the single kilde whose drawer it sits in.
    Func<string, string> AllVariablesForKilde,
    // Three strings that all undo something and can be on screen together, so each is named for
    // its own noun: ClearSearch empties the box, ClearFilters unticks the facets, ClearSelection
    // drops the row ticks. (Fhi.Metadata-5ghur)
    string ClearSearch,
    // A shared link to one variable shows only its row; this returns to everything the search and filters match.
    string ShowAllMatches,
    // A variable link's datasamling was not among the variable's (an id from another environment): the primary row is
    // shown instead (Fhi.Metadata-l9l2n.182).
    string LinkedDatasamlingNotFound,
    string SelectAllKilder,
    string ClearSelection,
    // One button, three payloads — see Handover in KildeSearch.Selection.cs. "Alle" over a
    // filtered list would promise the catalogue and hand over a slice. (Fhi.Metadata-5ghur)
    string ExploreVariables,
    string ExploreAllVariables,
    string ExploreFilteredVariables,
    // The drawer's datasamling marks. The column heading is screenreader-only, so it is the one
    // word a sighted reader never sees and the only thing naming the column to everyone else.
    string SelectDatasamlingColumn,
    // (name) — one mark's accessible name, for SelectKilde's reason one table further in.
    Func<string, string> SelectDatasamling,
    // (count) — under one kilde's name, and over the whole selection. Two sentences rather than
    // one reused: the row says how many of ITS datasamlinger are marked, the bar how many are
    // marked anywhere, and the row's number is a part of the bar's. (Fhi.Metadata-75yov)
    Func<int, string> MarkedDatasamlingCount,
    Func<int, string> SelectedDatasamlingCount,
    // What a mixed selection cannot reach on the obsolete union path, where marks travel as
    // datasamlinger alone and a variable in none of them is out of reach. (Fhi.Metadata-75yov)
    string MixedSelectionNote,
    // (names) — the ticked kilder that hold no datasamling and so add nothing to that selection.
    Func<string, string> KilderWithoutDatasamlinger,
    string SelectionDatasamlingerError,
    string RetrySelectionDatasamlinger,
    // Beside a marked selection too large for the address it would travel in (Fhi.Metadata-9huq2.13).
    string SelectionTooLarge,
    // The same, when nothing is ticked and the rows a search or facet leaves are what would travel.
    string FilteredTooLarge,
    // Kelda's filter panel. Its heading is FiltersTitle, and two of its four facet headings are
    // strings this record already holds: the kildetype facet is headed with ColumnKildetype and
    // the databehandler facet with FieldDataProcessor, because each facet is a filter over the
    // very column beside it — renaming the column has to rename the facet, and two strings could
    // not promise that. The two below name nothing else in this package.
    //
    // Headings only. The choices under them are EHDS and EU CURIEs, and their words are the
    // catalogue's own — fetched with the list from the vocabulary the API serves beside it, the
    // same editable master data the kilde view reads. This record held a copy of both vocabularies
    // for a while and it is deliberately gone: a table transcribed here is right on the day it is
    // written and drifts from then on, and the drift showed as a raw CURIE in the facet beside the
    // Norwegian word in the panel one click away.
    string FacetCategory,
    string FacetAccessLevel,

    // The variable explorer's own datakategori facet, which is NOT FacetCategory above. Kelda
    // filters kilder and heads its facet "Kategori"; Runa filters variables and heads the same
    // EHDS vocabulary "Datakategori (EHDS)", naming both the thing filtered and the vocabulary
    // the codes come from. Two surfaces, two headings, so two strings — sharing one would rename
    // both whenever either moved.
    //
    // The choices under it are the catalogue's own words, resolved through the property-metadata
    // vocabulary exactly as Kelda's are. No table of EHDS tokens belongs in this record; see the
    // note above FacetCategory for the drift that argument is drawn from.
    string FacetDataCategory,

    // The dataperiode facet's two fields. The heading is FieldDataPeriod, which this record
    // already holds — the facet filters the very column that word names.
    string FacetDateFrom,
    string FacetDateTo,

    // The sentence a field points at when what was typed is not a day inside its range. The ends
    // arrive already written in the field's format; a null end is an open one.
    Func<string?, string?, string> FacetDateInvalid,

    // The box that narrows a long facet's own values, and the sentence for when it narrows them to
    // none. The label takes the facet's heading because several boxes can be on screen at once, and
    // controls all announcing "Søk i verdiene" are controls a screen reader cannot tell apart.
    // Which facets get one is each panel's own answer — KildeSearch.Filters.cs for the
    // kildeutforsker, and VariableSearch.FilterPanel.cs's kilde facet, which words its own box.
    Func<string, string> FacetSearchLabel,
    string FacetSearchPlaceholder,
    string FacetSearchNoMatch,
    // A Kildeutforsker facet the search and the other filters leave nothing in (Fhi.Metadata-l9l2n.130).
    string FacetNoValuesLeft,
    // That kilde facet's own placeholder, because its box searches the whole tree below a kilde,
    // datasamlinger included, and nothing else said so. (Fhi.Metadata-35w0p.38)
    string FacetSearchPlaceholderKilder,
    // Why a variabelgruppe tick under a datasamling did nothing: the API takes at most this many. Runa's wording.
    Func<int, string> VariabelgruppeScopeLimit,
    // Said for a half-ticked kilde or datasamling in the kilde tree: how many values beneath it are chosen.
    Func<int, string> ChosenBelow,
    // The control that reveals the values a long facet's cap is holding back, and what it says once
    // it has. The number is the remainder the panel computes per render, never one written here.
    Func<int, string> ShowMoreFacetValues,
    string ShowFewerFacetValues,

    // The kilde's and the datasamling's description toggle, under the name (Fhi.Metadata-nebok).
    string DescriptionReadMore,
    string DescriptionShowLess,

    // The kilde page's code line and its two jump links, as Skuld's top has them (Fhi.Metadata-4ggs9).
    Func<string, string> CodeLineUpdated,
    Func<int, string> JumpToVariables,
    Func<int, string> JumpToDataCollections,
    // What a facet says in its own summary about how many of its values are ticked. It is drawn
    // only above zero, so no wording for none is needed — and none is wanted: "0 valgt" over a
    // facet nobody has touched is a filter reported where there is no filter.
    Func<int, string> FacetChosen,
    // How many values a Kelda facet has in all, beside that ticked count. The unit word is what
    // keeps "24 verdier" and "2 valgt" from reading as one number (Fhi.Metadata-35w0p.53).
    Func<int, string> FacetSize,
    // The panel's own disclosure, which is one control saying two things: the panel is folded away
    // on a narrow screen and this is what unfolds it. Both wordings are needed because a button
    // still reading "Vis avgrensning" over an open panel tells the reader the opposite of what pressing
    // it does.
    string ShowFilters,
    string HideFilters,
    // The heading when the source HAS delkilder, in either explorer: the section draws the tree,
    // so the word is about the source rather than about who renders it. See
    // KildeView.DefaultDataCollectionsHeading.
    string HeadingDelkilderAndDataCollections,
    string HierarchyLoading,
    string HierarchyLoaded,
    string HierarchyError,
    string HierarchyEmpty,
    string HierarchyRetry,
    string HierarchyMetadata,
    // The "Åpne" beside a datasamling or delkilde in the tree, and the names a screen reader reads:
    // a link list full of "Åpne" names nothing, so each name opens with the visible word (WCAG 2.5.3)
    // and goes on to say which datasamling or delkilde.
    string OpenDatasamling,
    Func<string, string> OpenDatasamlingNamed,
    Func<string, string> OpenDelkildeNamed,
    // The node icons are decorative and aria-hidden, so a datasamling's datakategorier are said in
    // words beside them or nowhere. Keyed by DataCategoryIcons.Order, and the retired slugs have no
    // key of their own: they resolve onto a successor and are read out under its name.
    Func<string, string> DataCategoryNamed,
    IReadOnlyDictionary<string, string> DataCategoryNames,
    // The sections Kelda has over a kilde and Runa has not, measured on the same source in both on
    // 2026-08-20. They are sections Kelda hands to KildeView.NamedSections rather than markup inside that
    // component, so their words sit here beside the rest of Kelda's rather than in the shared core.
    // Its own member rather than ColumnVariableCount reused, though both read "Variabler": that one
    // heads a column of numbers in the kilde list and is named for it, so a column that becomes
    // "Antall variabler" must not rename a section heading on its way past.
    string HeadingVariables,
    Func<int, string> AllVariablesInDatasamling,
    string HeadingAccessCriteria,
    string HeadingPrices,
    // The bodies of the two static blocks. Munin's Kelda writes them as markdown with links out to
    // helsedata.no and fhi.no; what stands here is one plain sentence each, because the blocks
    // themselves are Fhi.Metadata-ay3zz — where the open question is whether they belong at all in a
    // component embedded on helsedata.no, which is where their links point. A heading with nothing
    // under it reads as a rendering fault, so the sections say the one thing that is true either way
    // and name no URL this package would then own.
    //
    // Body... rather than the bare noun, for the reason ColumnVariableCount above carries its role:
    // these two sit three positions from the headings of the very sections they are the body of and
    // have the same type, so a bare `Prices` reads as a heading and swaps for HeadingPrices in
    // silence. The prefix is what makes the transposition visible at the construction site.
    string BodyAccessCriteria,
    string BodyPrices,
    // (count) — the variable section's one line. Assembled here rather than at the call site for the
    // reason KildeCount is: the singular is this language's business and not C#'s.
    Func<int, string> KildeVariableCount,
    // The lead of the sentence that ends in a Variabelreferanse link; "also" when Munin has variables too.
    string VariablesDescribedHere,
    string VariablesAlsoDescribedHere,
    // The Variables section's link to the variable explorer narrowed to the kilde, where the reference
    // sentence stands for a kilde without variables (Inge, #6509 follow-up).
    string VariablesInExplorer,
    // In place of a count of none, where the variables are documented somewhere else.
    string VariablesDescribedElsewhere,
    // The kilde list's «–» for a kilde Munin holds no variables for, link or not. The names keep
    // the old wording on purpose; the reader hears "registrert" (Fhi.Metadata-hvss1).
    string NoVariablesInMunin,
    string NoDatasamlingerInMunin,

    // (shown, total, filters, order, direction) — the kilde list's own "56 kilder av 66, avgrenset
    // av 2 filtre, sortert etter Variabler, synkende", assembled here for ResultSummary's reason:
    // where each clause sits is this language's grammar, and so is the plural. The filter clause
    // borrows that sibling's words and its place in the sentence, so the same fact is not told two
    // ways in two UIs. Still no row range, the list is never paged. Three ints — shown, total,
    // ticked values — then the order's label, null where the list is in the one the catalogue sent,
    // then the direction, which is always supplied and which each language words itself through
    // DirectionWord: it belongs to the order clause, so a language that drops that clause drops it.
    Func<int, int, int, string?, SortDirection, string> KildeCount,
    // (count) — "3 kilder valgt", the selection bar's own line. Its own member rather than
    // KildeCount reused, though both count kilder: that one says how many the search and the facets
    // left, this one how many of those the reader ticked, and the two sit one above the other on
    // screen. Swapped, each would read as a true sentence in the wrong place — the failure neither
    // one's own test can see.
    Func<int, string> SelectedKildeCount,
    // (name) — the accessible name of one row's checkbox. Every checkbox in a table needs one of
    // its own: "Velg" repeated down a column tells a reader moving from control to control nothing
    // about which row they are standing in.
    Func<string, string> SelectKilde,
    // (search, filters) — the kilde list's empty state, for a search or a set of facets that
    // matched none of them. A catalogue holding no kilder at all says NoKilder instead: the two ask
    // the reader to do different things. The facet count is in the sentence for the reason it is in
    // NoResults above — nothing matching *with two facets ticked* is a different thing to be told
    // than nothing matching at all, and the second reads as "this catalogue does not have it".
    Func<string?, int, string> NoKilderMatch,

    // Shown where the Variabelliste tab would otherwise sit, for a signed-out reader: helsedata's
    // own header already has a working Log in, so this names what it unlocks rather than
    // duplicating it. (Fhi.Metadata-4ifsa)
    string SignInForVariableLists,

    // A link to one of the reader's own lists (?listeId=): signed out, and a list that is not theirs.
    string SignInToOpenOwnList,
    string OwnListNotFound,

    // A list deleted elsewhere, said as it leaves the list picker; and the same beside a save button.
    Func<string, string> ListGone,
    string SaveListGone,

    // Saving a shared list made the list and not all its rows. The same press again adds the rest, unless a limit or
    // Munin refused them.
    Func<string, string> SharedListHalfSaved,
    string SharedListAddTheRest,
    string SharedListRowsRefused,

    // Munin refused some rows of a copied or shared list, or all of them. It does not say why, so neither does this.
    // (the new list, how many rows, their names when they are few) and (the list they came from).
    Func<string, int, IReadOnlyList<(string Variable, string? Datasamling)>, string> RowsNotSaved,
    Func<string, string> NoRowSaved,

    // A saved item from before lists named a datasamling, whose variable is in several: its
    // datasamling cell, and the picker in its panel that resolves it (Fhi.Metadata-d07al.1).
    string DatasamlingNotChosen,
    string ChooseDatasamlingLegend,
    string ChooseDatasamlingHint,
    string ChooseDatasamlingSave,
    string ChooseDatasamlingNone,
    string ChooseDatasamlingError,
    string ChooseDatasamlingNotCopied,
    Func<int, string> ChooseDatasamlingTooLong,
    string ChooseDatasamlingUnsaved,
    string ChooseDatasamlingBusy,
    string ChooseDatasamlingWrittenOver,
    // Why the result list's Datasamling column cannot be turned off.
    string DatasamlingColumnHint,
    // Read after a link to another site, which opens in a new window (WCAG 3.2.5, G201).
    string OpensInNewWindow,
    // The code picker on an opened list row's «Ønskede data» (Fhi.Metadata-emsc0.3.7).
    string PickerOpen,
    string PickerHeading,
    string PickerTabsLabel,
    string PickerSearchLabel,
    string PickerSearchHint,
    Func<int, string> PickerHits,
    string PickerTreeHeading,
    Func<string, string> PickerWithAllUnder,
    Func<int?, string> PickerExpired,
    string PickerChosen,
    Func<string, string> PickerRemove,
    Func<int, int, string> PickerChoiceCount,
    Func<int, string> PickerShowAllChosen,
    string PickerShowFewerChosen,
    Func<int, string> PickerCodeCount,
    Func<int, string> PickerFull,
    Func<int, string> PickerLeftOut,
    string PickerLoading,
    string PickerLoadError,
    string PickerSave,
    string PickerCancel,
    string PickerSaved,
    string PickerListUnavailable,
    Func<string, string> PickerInvalid,
    Func<string, string> PickerLeftList,
    Func<int, string> PickerTooMany,
    Func<int, int, string> PickerOverFromImport,
    Func<int, int, string> PickerShowingHits,
    Func<int, int, string> PickerShowingLevel,
    string PickerChooseHits,
    string PickerClearHits,
    Func<int, int, string> PickerOf,
    Func<int, string> PickerSelectedCodes,
    string PickerAllUnder,
    string PickerOlderChoice,
    Func<string, string> PickerShowInTree,
    Func<string, string> PickerNotInTree,
    string PickerBranchError,
    string PickerRetry,
    Func<string, string> PickerRetryFor,
    Func<string, string, string> PickerLevelCut,
    // The share view's column of chosen codes.
    string CodeSummaryHeading,

    // A signed-out reader's list in the browser (Fhi.Metadata-emsc0.3.12). Says what is kept where and what needs
    // sign-in, in a sentence each, and carries no consent text.
    string BrowserListKeptHere,
    string BrowserListApplication,
    string BrowserListSignInFor,
    string BrowserListNotKept,
    string BrowserListUnavailable,
    string BrowserListForeign,
    string BrowserListReadError,
    string BrowserListTooLongToShare,
    Func<string, string> BrowserListSavedAs,
    Func<string, int, string> BrowserListSavedButStillHere,
    Func<int, int, string> BrowserListRefused,
    Func<string, int, int, string> BrowserListPartlySaved,
    Func<int, string> RemoveRefusedFromBrowser,
    Func<int, int, string> BrowserListRefusedRemoved,
    string BrowserListRefusedNotRemoved,
    string BrowserListRowNotRemoved,
    Func<int, string> BrowserListFull,
    // Munin's per-person quotas (Fhi.Metadata-oiips.61), worded as Munin's own 409 words them.
    Func<int, string> ListLimitReached,
    Func<int, string> RowLimitReached,
    string ClearBrowserList,
    string ConfirmClearBrowserList,
    Func<int, string> BrowserListWaiting,
    string CarryBrowserListOver,
    string CarryBrowserListOverError,
    string CarryBrowserListOverAlreadySaving,
    // A list imported from the old helsedata: what did not come over, until the reader hides it (Fhi.Metadata-9huq2.37).
    Func<int, string> ImportReportHeading,
    string ImportReportAdvice,
    string ImportReportAdviceBesideDuplicates,
    Func<string?, string?, string> ImportReportCodes,
    string ImportReasonUnknownVariable,
    string ImportReasonUnknownDatasamling,
    string ImportReasonAmbiguous,
    Func<bool, bool, string> ImportReasonDuplicate,
    string ImportNoteLabel,
    string ImportDesiredDataLabel,
    string ImportNoteLeftOff,
    string ImportDesiredDataLeftOff,
    string ImportDuplicateDesiredDataLeftOff,
    Func<int, string> ImportSkippedLead,
    Func<bool, bool, bool, string> ImportSkippedFields,
    Func<int, string> ImportSkippedElsewhere,
    string ImportRemoveEntry,
    Func<int, string> ImportEntryPlace,
    string ImportHide)
{
    /// <summary>
    /// The label for a sort order. Every one that names a field uses the same words the result
    /// cards label that value with, so the button and the line it orders say the same thing.
    /// </summary>
    /// <remarks>
    /// Every member has its own arm, and an unknown one throws rather than falling through to
    /// the default order's label: a member added to <see cref="SortField"/> without a label here
    /// would otherwise put a button on screen claiming an order it does not ask for.
    /// </remarks>
    public string FieldLabel(SortField sort) => sort switch
    {
        // Not "Navn". The API's default order leads with kilde, not the name — see the remarks
        // on SortField.Default — so a button labelled Navn would describe an order the list is
        // not in, which is the one thing the live-region announcement exists to get right.
        SortField.Default => SortDefault,
        SortField.Name => ColumnVariable,
        SortField.Code => FieldCode,
        SortField.Kilde => FieldSource,
        SortField.Datasamling => FieldDataCollection,
        SortField.Variabelgruppe => FieldVariableGroup,
        SortField.DataType => FieldDataType,
        SortField.Status => FieldStatus,
        SortField.DataPeriod => FieldDataPeriod,
        _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "No label for this sort field.")
    };

    /// <summary>
    /// The label for one of the kilde list's orders: the word on its column heading, and the word
    /// the result sentence names the order by.
    /// </summary>
    /// <remarks>
    /// The heading's own strings rather than four of this record's own, which is what they were
    /// while a select offered the orders: each of those said which way it ran — "Flest variabler",
    /// "Opprettet (nyest først)" — and a heading cannot, because the reader reverses it by pressing
    /// it. The direction is a word of its own beside the sentence, from <see cref="DirectionName"/>.
    /// <para>
    /// An arm per member and a throw for anything else, for <see cref="FieldLabel"/>'s reason: an
    /// order added to <see cref="KildeSortOrder"/> without a word here would head its column with
    /// whichever label fell through to it, and the sentence over the table would then name an order
    /// the rows are not in. <see cref="KildeSortOrder.Standard"/> has no column and is never named
    /// in the sentence; the arm is what keeps the switch total.
    /// </para>
    /// </remarks>
    public string KildeOrderLabel(KildeSortOrder order) => order switch
    {
        KildeSortOrder.Standard => SortDefault,
        KildeSortOrder.Name => FieldName,
        KildeSortOrder.Variables => ColumnVariableCount,
        KildeSortOrder.SourceUpdated => ColumnSourceUpdated,
        KildeSortOrder.Established => ColumnEstablished,
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "No label for this kilde order.")
    };

    /// <summary>
    /// The kind of statistics a datasamling keeps, as a word rather than an API token.
    /// </summary>
    /// <remarks>
    /// Only <c>yearly</c> has ever been observed on the test API — 140 variables sampled on
    /// 2026-08-21 — so an unrecognised kind is shown as it arrived rather than hidden. A heading
    /// reading "Statistikk (accumulated)" is ugly and honest; one silently reading "Statistikk"
    /// would tell a reader these numbers mean something they may not.
    /// </remarks>
    public string StatisticsTypeLabel(string type) => type.ToLowerInvariant() switch
    {
        "yearly" or "årsbasert" => StatisticsYearly,
        "accumulated" or "akkumulert" => StatisticsAccumulated,
        _ => type
    };

    /// <summary>A datasamling's Frekvens as a word rather than an API token.</summary>
    /// <remarks>
    /// Keyed by Munin's camelCase <c>Frekvens</c> members, plus the English names stored before
    /// them, mapped as Munin's <c>FrekvensValueConverter</c> reads them (<c>continuous</c> is
    /// Hyppigere enn daglig). Anything else is shown as it arrived, as in <see cref="StatisticsTypeLabel"/>.
    /// </remarks>
    public string FrequencyLabel(string value) => KnownFrequencyLabel(value) ?? value;

    /// <summary>The same word, or null for a value that is not one of Munin's Frekvens members.</summary>
    internal string? KnownFrequencyLabel(string value) => value.ToLowerInvariant() switch
    {
        "sjeldnereennarlig" => FrequencyLessThanYearly,
        "arlig" or "yearly" => FrequencyYearly,
        "halvarlig" => FrequencyHalfYearly,
        "tertialvis" => FrequencyEveryFourMonths,
        "kvartalsvis" or "quarterly" => FrequencyQuarterly,
        "manedlig" or "monthly" => FrequencyMonthly,
        "ukentlig" or "weekly" => FrequencyWeekly,
        "daglig" or "daily" => FrequencyDaily,
        "hyppigereenndaglig" or "continuous" => FrequencyMoreThanDaily,
        _ => null
    };

    /// <summary>A version's status as a word, or as it arrived when we have not seen it before.</summary>
    /// <remarks>
    /// Only <c>Active</c> has come back from the test API - every version on every variable
    /// sampled, including ones long superseded. Historical is in the vocabulary and is handled, but
    /// has never been observed, so anything else is shown raw rather than guessed at or hidden.
    /// </remarks>
    public string VersionStatusLabel(string status) => status.ToLowerInvariant() switch
    {
        "active" or "aktiv" => VersionActive,
        "historical" or "historisk" => VersionHistorical,
        _ => status
    };

    /// <summary>
    /// What a control or a heading shows for a thing the catalogue left unnamed: its name, else its
    /// code, else <see cref="NotSpecified"/>. The flag says whether the answer is still the
    /// catalogue's Norwegian, so a caller does not mark a code with <c>lang</c>.
    /// </summary>
    /// <remarks>
    /// Applied at the render site and never on the contract: the kilde filter matches name and code
    /// separately, and DatasamlingView hides a description that repeats the name — both read the raw
    /// value and a fallback underneath them would reach both. (Fhi.Metadata-w13lk)
    /// </remarks>
    public (string Text, bool Norwegian) Named(string? name, string? code) =>
        !string.IsNullOrWhiteSpace(name) ? (name, true)
        : !string.IsNullOrWhiteSpace(code) ? (code, false)
        : (NotSpecified, false);

    /// <summary>
    /// <see cref="Named(string?, string?)"/> with the English name an English reader is shown
    /// (<see cref="ReaderLanguage.Pick"/>). Two flags, since an English name is a name but not Norwegian.
    /// </summary>
    public CatalogueName NamedFor(string? name, string? nameEn, string? code, string? reader)
    {
        var picked = ReaderLanguage.Pick(name, nameEn, reader);

        return !string.IsNullOrWhiteSpace(picked.Text) ? new(picked.Text, true, picked.Norwegian)
            : !string.IsNullOrWhiteSpace(code) ? new(code, false, false)
            : new(NotSpecified, false, false);
    }

    /// <summary>
    /// Prose for a kildetype token out of the table shipped in this package, falling back to what
    /// the API called it. <see cref="KildeTypeNameFromApi"/> is the reading that prefers the API.
    /// </summary>
    /// <remarks>
    /// A fallback rather than a throw, unlike <see cref="FieldLabel"/>: a new member of Munin's
    /// kildetype enum is a catalogue change, not a bug here. The fallback is the caller's own — the
    /// facet's resolved label, and the bare token wherever the token is all the payload carries —
    /// and either beats dropping a filter the API is still counting. A blank fallback for a token
    /// the table does not know is <see cref="NotSpecified"/>. (Fhi.Metadata-iv9xp)
    /// </remarks>
    public string KildeTypeLabel(string? value, string? fallback)
    {
        if (value is not null && KildeTypeNames.TryGetValue(value, out var name))
        {
            return name;
        }

        return string.IsNullOrWhiteSpace(fallback) ? NotSpecified : fallback;
    }

    /// <summary>The badge word for a kildetype, or null for one that wears no badge.</summary>
    /// <remarks>
    /// Absent and unrecognised answer alike on purpose: the badge says a kilde is one of the kinds
    /// the table names, so a kildetype nobody here has a word for is not one of them. And not
    /// <see cref="KildeTypeNameFromApi"/>, because this marks a row rather than rendering the
    /// vocabulary — the heading over that row already carries the API's word for the same value.
    /// </remarks>
    public string? KildeTypeBadge(string? value) =>
        value is not null && KildeTypeBadges.TryGetValue(value, out var badge) ? badge : null;

    /// <summary>
    /// What a facet or a heading shows for a kildetype the API has named, preferring the API's own
    /// word — unlike <see cref="KildeTypeLabel"/>, which prefers the table shipped in this package.
    /// </summary>
    /// <remarks>
    /// The vocabulary is editable master data on Munin's side and the label follows
    /// <c>Accept-Language</c>, so the API's word wins; an API predating that echoes the enum name —
    /// the value again, bar its casing — and only that reaches the shipped table. Under the table a
    /// kildetype that has a token keeps it rather than reading <see cref="NotSpecified"/>: one
    /// nobody has a word for yet is still a step in a trail and still a heading over some kilder,
    /// and its own name says more there than "not specified" does. A kilde carrying no kildetype at
    /// all has no token to keep, and that case — only that one — is <see cref="NotSpecified"/>.
    /// (Fhi.Metadata-3n6e1)
    /// </remarks>
    /// <param name="value">The kildetype token, or null or blank where a kilde carries none.</param>
    /// <param name="apiName">
    /// The facet's <c>displayName</c>: null or blank from an API predating resolved labels, and
    /// equal to <paramref name="value"/> bar its casing from one that echoes the enum name.
    /// </param>
    public string KildeTypeNameFromApi(string? value, string? apiName) =>
        !string.IsNullOrWhiteSpace(apiName)
        && !string.Equals(apiName, value, StringComparison.OrdinalIgnoreCase)
            ? apiName
            : KildeTypeLabel(value, string.IsNullOrWhiteSpace(apiName) ? value : apiName);

    /// <summary>
    /// Prose for an identification-level token, falling back to what the API called it.
    /// </summary>
    /// <remarks>
    /// A fallback rather than a throw, for the reason <see cref="KildeTypeLabel"/> has one — the
    /// tokens are Munin's own enum and a new member is a catalogue change, not a bug here. Only
    /// <c>indirectlyIdentifiable</c> appears in the captured payloads this repository holds; the
    /// rest of the table is the literal reading of Munin's spelling, so a token that never
    /// arrives costs nothing and one that does is not renamed into something it is not.
    /// </remarks>
    public string PersonIdentificationLabel(string? value)
    {
        if (value is not null && PersonIdentificationNames.TryGetValue(value, out var name))
        {
            return name;
        }

        return string.IsNullOrWhiteSpace(value) ? NotSpecified : value;
    }

    /// <summary>A language tag as a name to read, or the tag where there is no name for it.</summary>
    /// <remarks>
    /// The tag rather than a culture's own name: a host built with <c>InvariantGlobalization</c>
    /// answers every culture lookup with a throw, which is why CatalogueProperties avoids them too.
    /// </remarks>
    public string LanguageName(string tag) =>
        LanguageNames.TryGetValue(tag, out var name) ? name : tag;

    /// <summary>
    /// Prose for a kodeverk link's type, falling back to the token the API sent.
    /// </summary>
    /// <remarks>
    /// Two of the three words are the facets' own, deliberately: a helsefaglig kodeverk is the
    /// same thing whether it is being filtered on or read off a variable, and naming it twice
    /// over would be two vocabularies for one catalogue. Case-insensitive because the tokens are
    /// Munin's enum names rather than a contract about capitalisation, and a fallback rather
    /// than a throw for the reason <see cref="KildeTypeLabel"/> has one — a new kind of link is
    /// a catalogue change, not a bug here.
    /// </remarks>
    public string KodeverkTypeLabel(string type) => type switch
    {
        _ when Is(type, "Kildekodeverk") => Kildekodeverk,
        _ when Is(type, "AdministrativtKodeverk") => FacetAdministrativtKodeverk,
        _ when Is(type, "HelsefagligKodeverk") => FacetHelsefagligKodeverk,
        _ => type
    };

    private static bool Is(string value, string token) =>
        string.Equals(value, token, StringComparison.OrdinalIgnoreCase);

    /// <summary>The spellings a datatype was stored as before the codes, in either language, onto
    /// the code each means — mirrors <c>DatatypeNormalizer.Aliases</c> in the API and
    /// <c>DATATYPE_ALIAS_KEY</c> in Runa. They are stored values, never curated names.</summary>
    private static readonly Dictionary<string, string> DataTypeAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["string"] = "1",
        ["tekst"] = "1",
        ["integer"] = "2",
        ["int"] = "2",
        ["decimal"] = "3",
        ["boolean"] = "4",
        ["time"] = "5",
        ["date"] = "6",
        ["datetime"] = "7",
        ["uri"] = "8",
        ["base64binary"] = "9",
    };

    /// <summary>The code a stored datatype value means, so a legacy spelling finds the name the
    /// API gave its code. Anything that is not a known spelling is already a code, or is one this
    /// package has never heard of, and is returned unchanged. (Fhi.Metadata-l9l2n.49)</summary>
    public string CanonicalDataTypeCode(string value) =>
        DataTypeAliases.TryGetValue(value, out var code) ? code : value;

    /// <summary>The word for a direction, as the status line and the active button say it.</summary>
    /// <remarks>
    /// A switch with an arm per member rather than "descending, else ascending", for the same
    /// reason <see cref="FieldLabel"/> is one: a member added to <see cref="SortDirection"/>
    /// without a word here would be announced as ascending, and a list announced as ordered the
    /// opposite way to the order it is in is worse than one that fails loudly.
    /// </remarks>
    public string DirectionName(SortDirection direction) => DirectionWord(direction, Ascending, Descending);

    // «a, b og c»: the parts that are there, the last joined by the language's own word.
    private static string Listed(string and, params string?[] parts)
    {
        var present = parts.OfType<string>().ToList();
        return present.Count <= 1 ? string.Concat(present) : $"{string.Join(", ", present[..^1])} {and} {present[^1]}";
    }

    /// <summary>One of two words for a direction, chosen by an arm rather than by "else".</summary>
    /// <remarks>
    /// Static, and taking the two words rather than reading them off the record, because the one
    /// other caller is <see cref="KildeCount"/>'s lambda — handed to the constructor, so it cannot
    /// reach an instance member of the record it is being built into. That is also why the words
    /// below are constants: each language names its own direction, as it names its own order.
    /// </remarks>
    private static string DirectionWord(SortDirection direction, string ascending, string descending) =>
        direction switch
        {
            SortDirection.Ascending => ascending,
            SortDirection.Descending => descending,
            _ => throw new ArgumentOutOfRangeException(
                nameof(direction), direction, "No name for this sort direction.")
        };

    // The facet's own label, named once so the empty state cannot come to offer a toggle under a
    // name the filter panel no longer draws. (Fhi.Metadata-rkjlx)
    private const string ShowHistoricalNo = "Vis historiske";
    private const string ShowHistoricalEn = "Show historical";

    // The two direction words, once each: the record carries them and KildeCount's sentence puts
    // one of them in its order clause, and that lambda cannot read them back off the record.
    private const string AscendingNo = "stigende";
    private const string DescendingNo = "synkende";
    private const string AscendingEn = "ascending";
    private const string DescendingEn = "descending";

    /// <summary>What a list write refused at Munin's quota tells the reader.</summary>
    public string ListQuota(MuninExplorerListQuotaException refusal) =>
        refusal.Kind switch
        {
            ListQuotaKind.Lists => ListLimitReached(refusal.Limit),
            ListQuotaKind.Rows => RowLimitReached(refusal.Limit),
            _ => SaveError
        };

    // A fixed no-break space, as Munin groups it: nb-NO's own separator differs between ICU and Windows.
    private static readonly NumberFormatInfo NorwegianGrouping = new() { NumberGroupSeparator = "\u00A0" };

    private static readonly Texts No = new(
        Title: "Variabelutforsker",
        SearchLabel: "Søk i variabler",
        SearchPlaceholder: "Søk etter navn, kode, beskrivelse eller datakilde",
        SearchButton: "Søk",
        Loading: "Henter variabler …",
        ListsLoading: "Henter variabellistene dine …",
        RetryLists: "Prøv igjen",
        // Starts with the caption, so a voice-control user can say what they see (WCAG 2.5.3).
        RetryListsName: "Prøv igjen å hente listene",
        FiltersLoading: "Henter filtre …",
        FiltersUpdating: "Oppdaterer filtrene …",
        DataTypeLoading: "Henter …",
        Error: "Kunne ikke hente variabler nå. Prøv igjen om litt.",
        RateLimitError: "Du har gjort for mange forespørsler. Vent litt før du prøver igjen.",
        Retrying: "Prøver igjen …",
        RetrySearch: "Prøv søket på nytt",
        LinkLookupError: "Kunne ikke hente det lenken viser til nå. Prøv igjen om litt.",
        RetryLinkLookup: "Prøv lenken på nytt",
        NotSpecified: "Ikke oppgitt",
        NoValue: "Ingen",
        SortDefault: "Standard",
        BackToVariables: "Tilbake til variabler",
        ShowKildeVariables: "Vis bare variabler fra denne datakilden",
        ShowDatasamlingVariables: "Vis bare variabler fra denne datasamlingen",
        ShowDelkildeVariables: "Vis bare variabler fra denne delkilden",
        ShowVariabelgruppeVariables: "Vis variablene i variabelgruppen",
        ViewDatasamlingKilde: "Vis datakilden",
        ViewVariables: "Vis variablene",
        Ongoing: "Pågående",
        FieldKildePath: "Kildesti",
        FieldDataPeriod: "Dataperiode",
        DatasamlingCountCrumb: count => count == 1 ? "1 datasamling" : $"{count} datasamlinger",
        TabData: "Data",
        TabDetails: "Detaljer",
        ColumnPanel: "Åpen variabel",
        FieldLatestYearSet: "Siste \u00e5rssett",
        TabSearchResults: "Søkeresultat",
        TabVariableList: "Variabelliste",
        GroupPlacement: "Plassering",
        ColumnVariable: "Navn",
        Columns: "Kolonner",
        FieldDataType: "Datatype",
        FieldStatus: "Status",
        FieldCode: "Kode",
        FieldSource: "Kilde",
        FieldDataCollection: "Datasamling",
        FieldVariableGroup: "Variabelgruppe",
        FieldDescription: "Beskrivelse",
        KodeverkUnnamed: "Ukjent navn",
        NoKodeverkOrStatistics: "Ingen kodeverk eller statistikk registrert",
        ShowCodes: "Vis koder",
        HideCodes: "Skjul koder",
        ShowAllCodes: count => $"Vis alle ({count})",
        CodesLoading: "Henter koder …",
        CodesError: "Kunne ikke hente kodene nå. Prøv igjen om litt.",
        NoCodes: "Ingen kodeverdier tilgjengelig",
        CodesTooMany: count => $"Kodelisten har {count} koder, for mange til å vises her.",
        ColumnCodeValue: "Verdi",
        ColumnCodeName: "Navn",
        ColumnValidFrom: "Gyldig fra",
        ColumnValidTo: "Gyldig til",
        DetailLoading: "Henter detaljer …",
        DetailError: "Kunne ikke hente detaljene nå. Prøv igjen om litt.",
        DetailMissing: "Fant ingen detaljer for denne variabelen.",
        Kildekodeverk: "Kildekodeverk",
        ShowKilde: "Vis datakilde",
        HideKilde: "Skjul datakilde",
        ShowDelkilde: "Vis delkilde",
        HideDelkilde: "Skjul delkilde",
        ShowDatasamling: "Vis datasamling",
        HideDatasamling: "Skjul datasamling",
        KildeLoading: "Henter datakilden …",
        DatasamlingLoading: "Henter datasamlingen …",
        DelkildeLoading: "Henter delkilden …",
        KildeError: "Kunne ikke hente datakilden nå. Prøv igjen om litt.",
        DatasamlingError: "Kunne ikke hente datasamlingen nå. Prøv igjen om litt.",
        DelkildeError: "Kunne ikke hente delkilden nå. Prøv igjen om litt.",
        KildeMissing: "Fant ingen detaljer for denne datakilden.",
        DatasamlingMissing: "Fant ingen detaljer for denne datasamlingen.",
        DelkildeMissing: "Fant ingen detaljer for denne delkilden.",
        FieldLegalBasis: "Lovverk",
        FieldDataController: "Dataansvarlig",
        AccessViaHelsedata: "Søknaden behandles av Helsedataservice. Les søknadsveilederen før du søker.",
        AccessViaHelsedataFrom: "Søknaden behandles av Helsedataservice. Selve opplysningene får du fra {0}. Les søknadsveilederen før du søker.",
        AccessApply: "Søk om tilgang",
        AccessGuidePersonal: "Veileder for personidentifiserbare data",
        AccessGuideAnonymous: "Veileder for anonyme, aggregerte data",
        AccessDirect: "Du søker om tilgang direkte hos {0}. Se registerets egen side for krav og framgangsmåte.",
        AccessDirectByEmail: "Du søker om tilgang direkte hos {0}. Send søknaden til {1}.",
        AccessDirectWebsite: "Du søker om tilgang direkte hos {0}. Se registerets nettsted for hvordan du søker.",
        AccessApplyToRegistry: "Søk om tilgang hos registeret",
        AccessSendEmail: "Send e-post",
        AccessOpenData: "Publisert statistikk fra {0} er åpent tilgjengelig, uten søknad.",
        AccessSeeOpenData: "Se åpne data",
        AccessOpenDataNoLink: "Publisert statistikk fra {0} er åpent tilgjengelig, uten søknad. Vi har ikke en direkte lenke til statistikken",
        AccessOpenDataHomepage: ", men hjemmesiden er {1}.",
        FieldDataProcessor: "Databehandler",
        FieldPlaces: "Geografisk dekning",
        FieldPersonIdentification: "Grad av personidentifikasjon",
        HeroPersonIdentification: "Personidentifikasjon",
        FieldValidity: "Gyldighet",
        FieldInclusionCriteria: "Inklusjons- og eksklusjonskriterier",
        FieldWebsite: "Hjemmeside",
        FieldDataControllerOrgNumber: "Org.nr. dataansvarlig",
        FieldDataControllerHerId: "HER-ID dataansvarlig",
        FieldDataSourceHerId: "HER-ID datakilde",
        InheritedFromKilde: "Arvet fra kilden",
        InheritedFromDelkilde: "Arvet fra delkilden",
        FieldStatisticsType: "Statistikktype",
        FieldFrequency: "Frekvens",
        FieldCountingUnit: "Telleenhet",
        FieldVariableCount: "Antall variabler",
        FieldDataCollections: "Antall datasamlinger",
        HeadingContents: "Innhold",
        EyebrowDatasamling: "Datasamling",
        EyebrowDelkilde: "Delkilde",
        FieldNameOtherLanguage: "Navn på engelsk",
        FieldDescriptionOtherLanguage: "Beskrivelse på engelsk",
        EyebrowVariable: "Variabel",
        EyebrowInstrument: "Instrument",
        FieldInstruments: "Instrumenter",
        InstrumentLoading: "Henter instrumentet …",
        InstrumentMissing: "Fant ingen detaljer for dette instrumentet.",
        InstrumentError: "Kunne ikke hente instrumentet nå. Prøv igjen om litt.",
        AllVariablesInInstrument: count => count == 1 ? "Vis 1 variabel" : $"Vis alle {count} variabler",
        TrailLabel: "Brødsmulesti",
        HeadingMetadata: "Metadata",
        HeadingAccess: "Tilgang og ansvar",
        HeadingAboutDatasamling: "Om datasamlingen",
        HeadingSourceInformation: "Kildeinformasjon",
        HeadingStatistics: "Statistikk",
        FieldLastUpdated: "Sist oppdatert i katalogen",
        FieldCreatedInMunin: "Opprettet i katalogen",
        FieldTotalVariables: "Totalt antall variabler",
        CompleteRecordLeadKilde:
            "Seksjonene over er et utvalg. Under ligger alle feltene katalogen har om denne kilden, "
            + "slik de er registrert – bortsett fra felt som holder strukturerte data.",
        CompleteRecordLeadDelkilde:
            "Seksjonene over er et utvalg. Under ligger alle feltene katalogen har om denne delkilden, "
            + "slik de er registrert – bortsett fra felt som holder strukturerte data.",
        CompleteRecordLeadDatasamling:
            "Seksjonene over er et utvalg. Under ligger alle feltene katalogen har om denne "
            + "datasamlingen, slik de er registrert – bortsett fra felt som holder strukturerte data.",
        CompleteRecordLeadVariable:
            "Seksjonene over er et utvalg. Under ligger alle feltene katalogen har om denne variabelen, "
            + "slik de er registrert – bortsett fra felt som holder strukturerte data.",
        CompleteRecordSummary: "Alle felt, slik de er registrert",
        HeadingDataCollections: "Datasamlinger",
        DataCollectionsPeriodCaption: "Dataperiode: perioden variabelen har data for i hver datasamling.",
        FieldName: "Navn",
        VariableCountSuffix: "variabler",
        FieldKildeName: "Kildenavn",
        FieldKildeShortName: "Kortnavn",
        FieldVariableGroups: "Variabelgrupper",
        FieldYear: "\u00c5r",
        FieldMinimum: "Minimum",
        FieldMaximum: "Maksimum",
        FieldMean: "Gjennomsnitt",
        FieldStandardDeviation: "Standardavvik",
        StatisticsYearly: "\u00c5rsbasert",
        StatisticsAccumulated: "Akkumulert",
        FrequencyLessThanYearly: "Sjeldnere enn \u00e5rlig",
        FrequencyYearly: "\u00c5rlig",
        FrequencyHalfYearly: "Halv\u00e5rlig",
        FrequencyEveryFourMonths: "Tertialvis",
        FrequencyQuarterly: "Kvartalsvis",
        FrequencyMonthly: "M\u00e5nedlig",
        FrequencyWeekly: "Ukentlig",
        FrequencyDaily: "Daglig",
        FrequencyMoreThanDaily: "Hyppigere enn daglig",
        ColumnCategory: "Kategori",
        ColumnShareOfValid: "% av gyldige",
        ColumnCount: "Antall",
        ColumnLastUpdated: "Sist oppdatert",
        ShareOfValid: share => $"{share.ToString("0.#", CatalogueProperties.Formatting("nb-NO"))} %",
        FrequencyCaption: yearSet => string.IsNullOrWhiteSpace(yearSet)
            ? "Fordeling av gyldige verdier"
            : $"Fordeling av gyldige verdier ({yearSet})",
        CaseCount: count => count.ToString("N0", CatalogueProperties.Culture(ReaderLanguage.Norwegian)),
        CoverageValid: "gyldige",
        CoverageMissing: missing => $"{missing} mangler",
        CoverageShare: share => $"{share} % dekning",
        CoverageBarLabel: (valid, missing, share) => $"Dekning {share} %: {valid} gyldige, {missing} mangler",
        FigureMinimum: "Min",
        FigureMedian: "Median",
        FigureMaximum: "Maks",
        FigureMean: "Snitt",
        SuppressedCategories: "Statistisk avsløringskontroll: kategorier ikke oppsummert",
        SuppressedDescriptiveStatistics: "Statistisk avsløringskontroll: deskriptiv statistikk ikke gitt",
        StatisticsFromOlderYearSet: yearSet => $"Statistikken er fra årssett {yearSet}, det siste som har statistikk registrert.",
        ShowWholeVariable: "Vis hele variabelen",
        ExpandVariableDetail: name => $"Vis detaljer for {name}",
        CollapseVariableDetail: name => $"Skjul detaljer for {name}",
        ColumnActions: "Valg",
        SaveToList: "Lagre i liste",
        RemoveFromList: "Fjern fra liste",
        SavingToList: "Lagrer …",
        RemovingFromList: "Fjerner …",
        SavingAllResults: "Lagrer variablene …",
        FirstListName: "Min variabelliste",
        SaveError: "Kunne ikke lagre nå. Prøv igjen om litt.",
        SignInRequiredError: "Du er ikke logget inn. Logg inn for å lagre i listen.",
        SaveAllResults: "Lagre disse variablene",
        SavedAllResults: "Lagret",
        ConfirmSaveAll: count => $"Lagre alle {count} variablene i listen?",
        ConfirmSaveAllYes: "Ja, lagre dem",
        ConfirmSaveAllNo: "Nei",
        SaveAllTooMany: max => $"Begrens utvalget til høyst {max} variabler for å lagre dem samlet.",
        SavedAllStatus: (count, list) => count switch
        {
            null => $"Variablene er lagret i {list}.",
            0 => $"Alle variablene var allerede i {list}.",
            1 => $"1 variabel lagret i {list}.",
            _ => $"{count} variabler lagret i {list}.",
        },
        SavedInList: list => $"Lagret i liste {list}",
        NothingToSave: "Søket gir ingen variabler å lagre lenger.",
        MyListsHeading: "Mine variabellister",
        ChooseList: "Velg liste",
        NewListName: "Navn på ny liste",
        CreateList: "Opprett liste",
        NoListsYet: "Du har ingen variabellister ennå.",
        EmptyListHint: "Søk opp variabler i variabelutforskeren og velg «Lagre i liste».",
        GoToSearch: "Gå til variabelutforskeren",
        EmptyList: "Denne listen er tom.",
        RemoveFromThisList: "Fjern",
        ListLoadError: "Kunne ikke hente listen nå. Prøv igjen om litt.",
        AddNewList: "Legg til ny liste",
        NewListNamePlaceholder: "F.eks: Prosjekt ABC",
        CreatingList: "Oppretter …",
        CancelNameForm: "Avbryt",
        ListCreated: "Listen er opprettet.",
        ListRenamed: name => $"Listen heter nå «{name}».",
        ListCopied: name => $"Kopien «{name}» er laget og vises nå.",
        ListDeleted: name => $"Listen «{name}» er slettet.",
        RemovedFromList: name => $"{name} er fjernet fra listen.",
        ListRowsLoading: "Henter variablene i listen …",
        NoKilderInList: "Ingen kilder i listen ennå.",
        NoVariablesForTheseKilder: "Ingen variabler fra de valgte kildene.",
        ListVariableCount: count => count == 1 ? "1 variabel" : $"{count} variabler",
        ListPickerSearch: "Søk i listene dine",
        ListPickerSort: "Sorter",
        ListPickerSortName: "A–Å",
        ListPickerSortCreated: "Opprettet",
        ListPickerLists: "Lister",
        ListPickerRecent: "Nylig brukt",
        ListPickerAllByName: "Alle lister, A–Å",
        ListPickerAllByCreated: "Alle lister, nyeste først",
        ListPickerCreated: day => $"opprettet {day}",
        ListPickerImported: "Importert",
        ListPickerCount: (count, byName) => $"{count} lister, sortert {(byName ? "A–Å" : "nyeste først")}",
        ListPickerMatches: (matches, count) => matches == 1 ? $"1 av {count} lister passer" : $"{matches} av {count} lister passer",
        ListPickerNoMatch: "Ingen lister passer",
        ListPickerFound: "Treff",
        ListVariablesInRows: (variables, rows) =>
            $"{(variables == 1 ? "1 variabel" : $"{variables} variabler")} ({(rows == 1 ? "1 rad" : $"{rows} rader")})",
        ListLastModified: day => $"Sist endret: {day}",
        ListKildeCount: count => count == 1 ? "fra 1 datakilde" : $"fra {count} datakilder",
        FieldDesiredData: "Ønskede data",
        DesiredDataError: "Kunne ikke lagre ønskede data nå. Prøv igjen om litt.",
        FieldKodeverk: "Kodeverk",
        FieldStatistics: "Statistikk",
        FlagYes: "Ja",
        FlagNo: "Nei",
        DesiredDataTooLong: maxLength =>
            $"Andre ønsker til dataene kan ikke overstige {maxLength} tegn. Teksten er ikke lagret.",
        DesiredDataFieldTooLong: maxLength =>
            $"Ønskede data kan ikke overstige {maxLength} tegn. Teksten er ikke lagret.",
        DesiredDataHint: "Angi hvilke kodeverdier du ønsker å søke om",
        DesiredDataNote: "Andre ønsker til dataene (valgfritt)",
        TabNotes: "Mine notater",
        NotesLabel: "Egne notater",
        NotesTooLong: maxLength => $"Notatene kan ikke overstige {maxLength} tegn. Teksten er ikke lagret.",
        NotesError: "Kunne ikke lagre notatene nå. Prøv igjen om litt.",
        HasNotesMark: "Har notat",
        EndedVariablesMark: "Utgåtte variabler",
        EndedSectionIntro: "Disse variablene er utgått i katalogen. De telles ikke med i listen og er ikke med når du laster ned listen, men de blir med når du kopierer den.",
        EndedPagination: "Sider med utgåtte variabler",
        EmptyExceptEnded: "Listen har ingen variabler utenom de utgåtte.",
        NoVariablesForTheseKilderExceptEnded: "Ingen variabler fra de valgte kildene utenom de utgåtte.",
        EndedLoadError: "Kunne ikke hente de utgåtte variablene i listen nå. Prøv igjen om litt.",
        RenameListName: "Nytt navn på listen",
        RenameList: "Gi nytt navn",
        SaveListName: "Lagre navnet",
        SavingListName: "Lagrer …",
        DeleteList: "Slett listen",
        ConfirmDeleteList: "Slett denne listen? Det som står under Ønskede data og Egne notater, blir også slettet. Det kan ikke angres.",
        ConfirmDeleteYes: "Ja, slett listen",
        ConfirmDeleteNo: "Avbryt",
        ListActionError: "Kunne ikke endre listen nå. Prøv igjen om litt.",
        ShareList: "Del liste",
        ListIsEmpty: "Listen er tom",
        ShareCodeLabel: "Delekode",
        ShareLinkLabel: "Lenke til listen",
        ShareByEmail: "Send koden på e-post",
        ShareByEmailHint: hasLink => hasLink
            ? "Åpner e-postprogrammet ditt. Bruker du e-post i nettleseren, kopier delekoden eller lenken over i stedet."
            : "Åpner e-postprogrammet ditt. Bruker du e-post i nettleseren, kopier delekoden over i stedet.",
        ShareMailSubject: name => $"Delt variabelliste: {name}",
        ShareMailBody: (code, link) => link is null
            ? $"Åpne listen med delekoden {code}. Koden virker i opptil 90 dager."
            : $"Åpne listen med delekoden {code}, eller med denne lenken: {link} Koden virker i opptil 90 dager.",
        ShareValidity: "Koden slutter å virke hvis du sletter listen, og senest etter 90 dager.",
        ShareContents: "Den som åpner listen, ser den slik den var da koden ble laget: navnet, variablene og verdiene du hadde valgt under Ønskede data. Teksten du har skrevet der og Egne notater blir ikke delt, og det du endrer senere, vises ikke.",
        BrowserShareValidity: "Koden virker i 90 dager, også om du tømmer listen her. Den kan ikke trekkes tilbake.",
        ShareError: "Kunne ikke dele listen nå. Prøv igjen om litt.",
        ShareVariable: "Del variabel",
        CopyVariableLink: "Kopier lenke",
        VariableLinkCopied: "Lenken er kopiert.",
        VariableLinkNotCopied: "Nettleseren tillot ikke kopiering. Kopier lenken under.",
        VariableLinkLabel: "Lenke til variabelen",
        SendVariableByEmail: "Send via e-post",
        SendByEmailHint: "Åpner e-postprogrammet ditt. Bruker du e-post i nettleseren, kopier lenken i stedet.",
        ShareVariableMailSubject: name => $"Variabel: {name}",
        ShareVariableMailBody: (name, link) => $"{name}: {link}",
        OpenSharedList: "Åpne delt liste",
        SharedListCodeLabel: "Delekode for listen du vil åpne",
        OpenSharedListSubmit: "Åpne listen",
        SharedListEyebrow: "Delt liste",
        SaveSharedList: "Lagre som min liste",
        SaveSharedListName: "Navn på din kopi av listen",
        SaveSharedListLeavesValues: "Listen din får variablene, men ikke det som står under Ønskede verdier.",
        SaveSharedListSubmit: "Lagre listen",
        CloseSharedList: "Lukk delt liste",
        CloseMenu: "Lukk",
        SignInToSaveSharedList: "Logg inn for å lagre listen som din egen.",
        SharedListNotFound: code => $"Fant ingen delt liste med koden {code}. En kode virker i opptil 90 dager, og slutter å virke hvis listen slettes.",
        SharedListError: "Kunne ikke åpne den delte listen nå. Prøv igjen om litt.",
        ListNameRequired: "Skriv et navn på listen.",
        ListNameTooLong: "Navnet kan være høyst 200 tegn.",
        ListNameTaken: "Du har allerede en liste med dette navnet. Velg et annet navn.",
        CopyList: "Kopier liste",
        CopyListName: "Navn på kopien",
        CopyListSubmit: "Kopier listen",
        DefaultCopyName: name => $"{name} - kopi",
        CopyListLeavesDesiredData: "Kopien får variablene, men ikke det som står under Ønskede data og Egne notater.",
        CopyIncomplete: "Kopien er ufullstendig: ikke alle variablene ble kopiert. Listen under viser det som kom med.",
        CopyIncompleteElsewhere: name => $"Kopien «{name}» er ufullstendig: ikke alle variablene ble kopiert.",
        EmptyListAction: "Tøm liste",
        MoreActions: "Flere valg",
        ConfirmEmptyList: "Fjerne alle variabler fra denne listen? Det som står under Ønskede data og Egne notater, blir også slettet. Det kan ikke angres.",
        ConfirmEmptyYes: "Ja, tøm listen",
        ConfirmEmptyNo: "Nei",
        VariableNoLongerAvailable: "Variabelen er ikke tilgjengelig lenger",
        DownloadList: "Last ned",
        DownloadXlsx: "Excel",
        DownloadCsv: "CSV",
        DownloadXlsxHint: ".xlsx",
        DownloadCsvHint: ".csv",
        IncludeKodeverk: "Ta med kodeverk",
        DownloadError: "Kunne ikke laste ned nå. Prøv igjen om litt.",
        Downloading: "Laster ned …",
        DownloadingXlsx: "Laster ned Excel …",
        DownloadingCsv: "Laster ned CSV …",
        DownloadDone: "Nedlastingen er klar.",
        DownloadSelection: "Last ned utvalg",
        DownloadSelectionLarge: count => $"Utvalget har {count} treff. Nedlastingen kan ta litt tid.",
        HeadingKodeverk: "Kodeverk",
        HeadingVersionHistory: "Versjonshistorikk",
        VersionUnnamed: "Versjon uten navn",
        VersionCurrent: "Gjeldende",
        VersionActive: "Aktiv",
        VersionHistorical: "Historisk",
        FieldValidFrom: "Gyldig fra",
        FieldValidTo: "Gyldig til",
        PersonIdentificationNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["directlyIdentifiable"] = "Direkte identifiserbar",
            ["indirectlyIdentifiable"] = "Indirekte identifiserbar",
            ["pseudonymous"] = "Pseudonymisert",
            ["deIdentified"] = "Avidentifisert",
            ["anonymous"] = "Anonym"
        },
        LanguageNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["no"] = "Norsk",
            ["en"] = "Engelsk"
        },
        FiltersTitle: "Avgrens treffene",
        ClearFilters: "Fjern alle filtre",
        ActiveFiltersTitle: "Aktive filtre",
        RemoveFilter: value => $"Fjern filteret {value}",
        FilterInFacet: (facet, value) => $"{facet}: {value}",
        AdvancedSearch: "Avansert søk",
        AdvancedSearchCount: count => $"Avansert søk ({count})",
        AdvancedSearchAllMustHold: "Alle betingelsene må være oppfylt. Fasettene du har valgt, gjelder i tillegg.",
        AdvancedSearchUnavailable: "Avansert søk er ikke tilgjengelig akkurat nå. Prøv igjen senere.",
        ConditionLegend: number => $"Betingelse {number}",
        ConditionField: "Felt",
        ConditionOperator: "Operator",
        ConditionValue: "Verdi",
        ConditionFrom: "Fra",
        ConditionTo: "Til",
        AddCondition: "Legg til betingelse",
        RemoveCondition: number => $"Fjern betingelse {number}",
        ResetConditions: "Nullstill",
        ShowConditionHits: "Vis treff",
        EditAdvancedSearch: "Endre avansert søk",
        ConditionDateInvalid: "Skriv en gyldig dato.",
        ConditionRangeInvalid: "Skriv to gyldige datoer, den første ikke senere enn den andre.",
        ConditionText: (field, op, value) => $"{field} {op} {value}",
        QuotedConditionValue: value => $"«{value}»",
        ConditionFieldNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["navn"] = "Navn",
            ["kode"] = "Kode",
            ["beskrivelse"] = "Beskrivelse",
            ["tilhorighet"] = "Kilde, datasamling eller variabelgruppe",
            ["tilgangsniva"] = "Tilgangsnivå",
            ["personidentifikasjon"] = "Grad av personidentifikasjon",
            ["gyldigFra"] = "Gyldig fra",
            ["mesh"] = "Emneord (MeSH)"
        },
        ConditionOperatorNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["inneholder"] = "inneholder",
            ["erLik"] = "er lik",
            ["begynnerMed"] = "begynner med",
            ["inneholderIkke"] = "inneholder ikke",
            ["mellom"] = "mellom",
            ["for"] = "før",
            ["etter"] = "etter",
            ["erEnAv"] = "er en av",
            ["erIkkeEnAv"] = "er ikke en av",
            ["harAlle"] = "har alle"
        },
        MeshSearchLabel: "Søk etter emneord",
        MeshSearchHint: "Skriv starten av et navn, minst to tegn, eller en MeSH-ID som D003920. Et emneord finner også det som har et smalere emneord.",
        MeshSearchButton: "Søk",
        MeshSearchTooShort: "Skriv minst to tegn.",
        MeshSearchHits: count => count == 0 ? "Ingen emneord passer." : $"{count} emneord passer.",
        MeshSearchCut: shown => $"Viser de første {shown} emneordene som passer. Skriv mer for å snevre inn.",
        MeshSearching: "Søker …",
        MeshPickNone: "Søk og velg minst ett emneord, eller fjern betingelsen.",
        MeshSearchFailed: "Kunne ikke søke i emneordene akkurat nå. Prøv igjen.",
        MeshTermsLegend: "Emneord",
        MeshTermLimit: max => $"Du kan velge høyst {max} emneord.",
        MeshTooManyTerms: max => $"Avansert søk kan ha høyst {max} ulike emneord til sammen.",
        MeshAttribution: "MeSH (Medical Subject Headings) er fra U.S. National Library of Medicine. Den norske oversettelsen er fra Helsebiblioteket (utgave 2019).",
        ExpandAllFacets: "Utvid alle",
        CollapseAllFacets: "Skjul alle",
        LevelLines: "Nivålinjer",
        NodeIcons: "Ikoner",
        IconLegend: "Ikonforklaring",
        ExpandBranch: "Vis nivåene under",
        CollapseBranch: "Skjul nivåene under",
        FacetsExpanded: "Alle gruppene er utvidet.",
        FacetsCollapsed: "Alle gruppene er skjult.",
        FilterError: "Kunne ikke oppdatere filtrene nå. Tallene kan være utdaterte.",
        RetryFilters: "Prøv filtrene på nytt",
        // helsedata's own variable page calls it this, rather than Munin's "Kildetype".
        FacetKildeType: "Type datakilde",
        FacetFilter: "Ferdige utvalg",
        FacetDataType: "Datatype",
        FacetHelsefagligKodeverk: "Helsefaglig kodeverk",
        FacetAdministrativtKodeverk: "Administrativt kodeverk",
        FacetInstrument: "Instrument",
        FacetOther: "Andre valg",
        HasKildekodeverk: "Har kildekodeverk",
        IncludeHistorical: ShowHistoricalNo,
        NoVariabelgrupper: "Velg en datakilde for å se variabelgrupper.",
        FieldDelkilde: "Delkilde",
        HierarchyTrail: "Valgt hierarki",
        KildeTypeNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sentraltHelseregister"] = "Sentralt helseregister",
            ["nasjonaltMedisinskKvalitetsregister"] = "Nasjonalt medisinsk kvalitetsregister",
            ["annetMedisinskKvalitetsregister"] = "Annet medisinsk kvalitetsregister",
            ["befolkningsbasertHelseundersokelse"] = "Befolkningsbasert helseundersøkelse",
            ["biobank"] = "Biobank",
            ["annenDatakilde"] = "Annen datakilde",
            ["forskningsprosjekt"] = "Forskningsprosjekt",
            ["manueltOpprettet"] = "Manuelt opprettet"
        },
        KildeTypeBadges: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["biobank"] = "Biobank"
        },
        Ascending: AscendingNo,
        Descending: DescendingNo,
        Pagination: "Paginering",
        SkipToPagination: "Hopp til paginering",
        Previous: "Forrige",
        Next: "Neste",
        PreviousLabel: "Forrige side",
        NextLabel: "Neste side",
        VariablesPerPage: "Variabler per side",
        GoToPageLabel: page => $"Gå til side {page}",
        CurrentPageLabel: page => $"Viser side {page}",
        // The whole sentence, ordering clause included, because the comma and where the clause
        // sits are this language's grammar and not something to fix in C#.
        ResultSummary: (from, to, total, search, filters, field, direction) =>
        {
            var count = total == 1 ? "1 variabel" : $"{total} variabler";
            // One page of a longer list, so say which rows these are rather than captioning
            // rows 26 to 50 as though they were the first 25 of 312.
            var found = from <= 1 && to >= total
                ? $"{count} funnet"
                : $"Viser {from}–{to} av {count} funnet";
            var forSearch = search is null ? "" : $" for «{search}»";
            var narrowed = filters switch
            {
                0 => "",
                1 => ", avgrenset av 1 filter",
                _ => $", avgrenset av {filters} filtre"
            };
            return $"{found}{forSearch}{narrowed}, sortert på {field}, {direction}";
        },
        CrumbMore: (text, others) => $"{text} (+{others})",
        CrumbLabel: text => $"{text} – avgrens til dette nivået",
        NoResults: (search, filters, historicalHidden) =>
        {
            var forSearch = search is null ? "Ingen variabler passet søket" : $"Ingen variabler passet søket «{search}»";
            var matched = filters == 0 ? $"{forSearch}." : $"{forSearch} med filtrene som er valgt.";
            return historicalHidden
                ? $"{matched} Historiske variabler er ikke med – slå på «{ShowHistoricalNo}» for å se utgåtte variabler."
                : matched;
        },
        KildeTitle: "Kildeutforsker",
        KildeSearchLabel: "Søk i kilder",
        KildeSearchPlaceholder: "Søk etter navn, kode eller kortnavn",
        KildeListLoading: "Laster kilder …",
        KildeListError: "Kunne ikke laste kilder nå. Prøv igjen om litt.",
        RetryKildeList: "Prøv å laste kildene på nytt",
        NoKilder: "Ingen kilder er registrert ennå.",
        BackToKilder: "Tilbake til kildeutforsker",
        BackToKilde: "Tilbake til datakilden",
        StatusActive: "Aktiv",
        StatusPassive: "Passiv",
        ColumnKildetype: "Kildetype",
        ColumnVariableCount: "Variabler",
        ColumnEstablished: "Opprettet",
        ColumnDelkildeCount: "Delkilder",
        ColumnImported: "Importert",
        ColumnSourceUpdated: "Sist endret",
        ColumnKodeverkShare: "Kodeverk %",
        ColumnStatisticsShare: "Statistikk %",
        ShareNotMeasured: "ikke målt",
        ExpandDatasamlinger: name => $"Vis datasamlinger for {name}",
        CollapseDatasamlinger: name => $"Skjul datasamlinger for {name}",
        ColumnExpand: "Vis datasamlinger",
        DatasamlingerFor: name => $"Datasamlinger for {name}",
        DatasamlingerLoaded: count => count == 1 ? "1 datasamling" : $"{count} datasamlinger",
        NoDatasamlinger: "Ingen datasamlinger registrert",
        AllVariablesForKilde: name => $"Vis alle variabler i {name}",
        ClearSearch: "Tøm søket",
        ShowAllMatches: "Vis alle treff",
        LinkedDatasamlingNotFound: "Fant ikke datasamlingen lenken viste til. Variabelen vises i sin hoveddatasamling.",
        SelectAllKilder: "Velg alle synlige kilder",
        ClearSelection: "Nullstill utvalg",
        ExploreVariables: "Utforsk variabler for utvalget",
        ExploreAllVariables: "Utforsk alle variabler",
        ExploreFilteredVariables: "Utforsk variabler for treffene",
        SelectDatasamlingColumn: "Velg",
        SelectDatasamling: name => $"Velg {name}",
        MarkedDatasamlingCount: count =>
            count == 1 ? "1 datasamling merket" : $"{count} datasamlinger merket",
        SelectedDatasamlingCount: count =>
            count == 1 ? "1 datasamling valgt" : $"{count} datasamlinger valgt",
        MixedSelectionNote:
            "Variabler som ikke ligger i en datasamling, blir ikke med i utvalget.",
        KilderWithoutDatasamlinger: names =>
            $"Disse kildene har ingen datasamlinger og bidrar ikke til utvalget: {names}.",
        SelectionDatasamlingerError:
            "Kunne ikke hente datasamlingene for alle kildene som er valgt.",
        RetrySelectionDatasamlinger: "Prøv å hente datasamlingene på nytt",
        SelectionTooLarge: "Utvalget er for stort til å utforske samlet. Fjern noen kilder eller datasamlinger.",
        FilteredTooLarge: "Søket gir for mange kilder til å utforske samlet. Snevr inn søket eller filtrene.",
        FacetCategory: "Kategori",
        FacetDataCategory: "Datakategori (EHDS)",
        FacetDateFrom: "Fra og med",
        FacetDateTo: "Til og med",
        FacetDateInvalid: (min, max) => (min, max) switch
        {
            ({ } from, { } to) => $"Velg en gyldig dato fra og med {from} til og med {to}.",
            ({ } from, null) => $"Velg en gyldig dato fra og med {from}.",
            (null, { } to) => $"Velg en gyldig dato til og med {to}.",
            _ => "Velg en gyldig dato."
        },
        FacetAccessLevel: "Tilgangsnivå",
        FacetSearchLabel: heading => $"Søk i {heading}",
        FacetSearchPlaceholder: "Søk i verdiene",
        FacetSearchNoMatch: "Ingen verdier passer søket",
        FacetNoValuesLeft: "Ingen verdier igjen med det som er valgt",
        FacetSearchPlaceholderKilder: "Søk etter kilde eller datasamling",
        VariabelgruppeScopeLimit: max => $"Du kan velge opptil {max} variabelgrupper under datasamlinger i kildefilteret. Fjern et valg før du legger til flere.",
        ChosenBelow: count => $"({count} valgt under)",
        ShowMoreFacetValues: hidden => $"Vis {hidden} til",
        ShowFewerFacetValues: "Vis færre",
        DescriptionReadMore: "Les mer",
        DescriptionShowLess: "Vis mindre",
        CodeLineUpdated: day => $"sist oppdatert i katalogen {day}",
        JumpToVariables: count => count == 1 ? "Vis 1 variabel" : $"Vis {count} variabler",
        JumpToDataCollections: count => count == 1 ? "Se datasamlingen" : $"Se de {count} datasamlingene",
        FacetChosen: chosen => $"{chosen} valgt",
        FacetSize: size => size == 1 ? "1 verdi" : $"{size} verdier",
        ShowFilters: "Vis avgrensning",
        HideFilters: "Skjul avgrensning",
        HeadingDelkilderAndDataCollections: "Delkilder og datasamlinger",
        HierarchyLoaded: "Strukturen er lastet. Du kan nå utforske delkilder, datasamlinger og variabelgrupper.",
        HierarchyLoading: "Laster delkilder, datasamlinger og variabelgrupper …",
        HierarchyError: "Kunne ikke laste delkilder, datasamlinger og variabelgrupper nå.",
        HierarchyEmpty: "Ingen delkilder, datasamlinger eller variabelgrupper er tilgjengelige.",
        HierarchyRetry: "Prøv å laste strukturen på nytt",
        HierarchyMetadata: "Beskrivelser og gyldighetsperioder",
        OpenDatasamling: "Åpne",
        OpenDatasamlingNamed: name => $"Åpne datasamlingen {name}",
        OpenDelkildeNamed: name => $"Åpne delkilden {name}",
        DataCategoryNamed: names => $"Datakategori: {names}.",
        DataCategoryNames: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PHDR"] = "Befolkningsbaserte helseregistre",
            ["MRMR"] = "Medisinske registre og dødsårsaksregistre",
            ["RMMD"] = "Legemiddel- og utstyrsregistre",
            ["HPML"] = "Helsepersonell og autorisasjon",
            ["RPDG"] = "Forskningskohorter og helseundersøkelser",
            ["RQSH"] = "Forskningsstudier og kliniske utprøvinger",
            ["NRPE"] = "Publisert forskningsdokumentasjon",
            ["EHRS"] = "Pasientjournaler",
            ["HRAD"] = "Administrative helsedata",
            ["EHCT"] = "Helsetjenestebehov og -utgifter",
            ["EINS"] = "Biobanker og prøvesamlinger",
            ["HGPD"] = "Genetiske og genomiske data",
            ["PGEH"] = "Omikkdata (proteom, metabolom m.m.)",
            ["IDHP"] = "Smittsomme sykdommer og patogener",
            ["DIOH"] = "Helsedeterminanter",
            ["EMRD"] = "Data fra medisinsk utstyr",
            ["WELA"] = "Data fra helseapper",
            ["other"] = "Annet"
        },
        HeadingVariables: "Variabler",
        AllVariablesInDatasamling: count => count == 1 ? "Vis 1 variabel" : $"Vis alle {count} variabler",
        HeadingAccessCriteria: "Kriterier for tilgang til data",
        HeadingPrices: "Priser",
        BodyAccessCriteria: "Kriteriene for tilgang til data fra denne kilden, og hvordan du søker, "
                        + "er beskrevet på helsedata.no.",
        BodyPrices: "Prisene for utlevering av data fra denne kilden er beskrevet på helsedata.no.",
        KildeVariableCount: count => count == 1
            ? "1 publisert variabel i denne kilden."
            : $"{count} publiserte variabler i denne kilden.",
        VariablesDescribedHere: "Variablene er beskrevet her:",
        VariablesAlsoDescribedHere: "Variablene er også beskrevet her:",
        VariablesInExplorer: "Se variablene i Variabelutforskeren",
        VariablesDescribedElsewhere: "Beskrevet utenfor helsedata.no",
        NoVariablesInMunin: "Ingen variabler registrert",
        NoDatasamlingerInMunin: "Ingen datasamlinger registrert",
        KildeCount: (shown, total, filters, order, direction) =>
            (shown == 1 ? "1 kilde" : $"{shown} kilder")
            + (shown == total ? "" : $" av {total}")
            + (filters switch
            {
                0 => "",
                1 => ", avgrenset av 1 filter",
                _ => $", avgrenset av {filters} filtre"
            })
            + (order is null
                ? ""
                : $", sortert etter {order}, {DirectionWord(direction, AscendingNo, DescendingNo)}"),
        SelectedKildeCount: count => count == 1 ? "1 kilde valgt" : $"{count} kilder valgt",
        SelectKilde: name => $"Velg {name}",
        NoKilderMatch: (search, filters) =>
        {
            if (search is null)
            {
                return "Ingen kilder samsvarer med filtrene som er valgt.";
            }

            var forSearch = $"Ingen kilder samsvarer med søket «{search}»";

            return filters == 0 ? $"{forSearch}." : $"{forSearch} og filtrene som er valgt.";
        },
        SignInForVariableLists: "Logg inn for å lage og bruke egne variabellister.",
        SignInToOpenOwnList: "Logg inn for å åpne variabellisten lenken viser til.",
        OwnListNotFound: "Fant ikke variabellisten lenken viser til. Den kan være slettet, eller høre til en annen bruker.",
        ListGone: name => $"Listen «{name}» finnes ikke lenger. Den kan være slettet i en annen fane.",
        SaveListGone: "Listen finnes ikke lenger. Prøv igjen for å lagre i en annen liste.",
        SharedListHalfSaved: name => $"Listen «{name}» er laget, men ikke alle variablene kom med.",
        SharedListAddTheRest: "Prøv igjen om litt, så blir resten lagt til.",
        SharedListRowsRefused: "Det hjelper ikke å prøve igjen.",
        RowsNotSaved: (name, rows, which) =>
            $"Listen «{name}» er laget, men {(rows == 1 ? "1 rad" : $"{rows} rader")} kunne ikke lagres i den"
            + (which.Count == 0 ? "." : $": {string.Join(", ", which.Select(w => w.Datasamling is { } d ? $"«{w.Variable}» ({d})" : $"«{w.Variable}»"))}."),
        NoRowSaved: name => $"Ingenting i «{name}» kunne lagres i en ny liste, så det ble ikke laget noen.",
        DatasamlingNotChosen: "Datasamling ikke valgt",
        ChooseDatasamlingLegend: "Velg datasamling",
        ChooseDatasamlingHint: "Variabelen ble lagret før lista skilte mellom datasamlinger, og den finnes i flere. Velg én eller flere. Ønskede data og notatene dine blir med.",
        ChooseDatasamlingSave: "Lagre valget",
        ChooseDatasamlingNone: "Velg minst én datasamling.",
        ChooseDatasamlingError: "Kunne ikke lagre valget nå. Prøv igjen om litt.",
        ChooseDatasamlingNotCopied: "Ønskede data og notatene dine kunne ikke tas med til alle datasamlingene du valgte. Raden står som før, med tekst, koder og notater.",
        ChooseDatasamlingTooLong: max => $"Teksten eller notatene blir over {max} tegn sammen med det som står på en av datasamlingene fra før. Raden står som før. Kort ned en av tekstene og prøv igjen.",
        ChooseDatasamlingUnsaved: "Ønskede data eller notater er ikke lagret, på denne raden eller på en datasamling du valgte. Raden står som før. Kort ned teksten hvis den er for lang, og prøv igjen.",
        ChooseDatasamlingBusy: "Et annet valg lagres nå. Vent litt før du lagrer dette.",
        ChooseDatasamlingWrittenOver: "Valget er ikke lagret. Noe du lagret på en av variabelens rader i mellomtiden, kan være erstattet. Se over radene og prøv igjen.",
        DatasamlingColumnHint: "Datasamling vises alltid, fordi den skiller radene for samme variabel.",
        OpensInNewWindow: "(åpnes i nytt vindu)",
        PickerOpen: "Velg fra kodelisten",
        PickerHeading: "Ønskede verdier",
        PickerTabsLabel: "Kodelister på variabelen",
        PickerSearchLabel: "Søk på kode eller navn",
        PickerSearchHint: "For eksempel «diabetes» eller «E1»",
        PickerHits: count => count == 1 ? "1 treff" : $"{count} treff",
        PickerTreeHeading: "Bla i kodelisten",
        PickerWithAllUnder: code => $"{code} med alt under",
        PickerExpired: year => year is { } y ? $"utgått {y}" : "utgått",
        PickerChosen: "Valgt",
        PickerRemove: choice => $"Fjern {choice}",
        PickerChoiceCount: (count, max) => $"{count} av {max} valg",
        PickerShowAllChosen: count => $"Vis alle {count} valgte",
        PickerShowFewerChosen: "Vis færre",
        PickerCodeCount: count => count == 1 ? "1 kode" : $"{count} koder",
        PickerFull: max => $"Du har valgt {max}, som er det meste én variabel kan ha.",
        PickerLeftOut: max => $"Det var ikke plass til alle kodene du valgte, og ingenting er lagret. Én variabel kan ha høyst {max}. Velg de kodene du vil ha, og lagre på nytt.",
        PickerLoading: "Henter koder …",
        PickerLoadError: "Kunne ikke hente kodelisten nå. Prøv igjen om litt.",
        PickerSave: "Lagre",
        PickerCancel: "Avbryt",
        PickerSaved: "Lagret",
        PickerListUnavailable: "Kodelisten kan ikke leses nå, så valgene er ikke lagret. Prøv igjen om litt.",
        PickerInvalid: choice => $"{choice} finnes ikke i kodelisten. Fjern det og lagre igjen.",
        PickerLeftList: choice => $"{choice} finnes ikke lenger i kodelisten. Fjern det.",
        PickerTooMany: max => $"Høyst {max} valg per variabel.",
        PickerOverFromImport: (max, count) => $"Velg høyst {max} kodevalg; dette elementet har {count} fra importen. Fjern noen før du lagrer.",
        PickerShowingHits: (shown, total) => $"Viser {shown} av {total}. Søk smalere.",
        PickerShowingLevel: (shown, total) => $"Viser {shown} av {total}. Søk for å finne resten.",
        PickerChooseHits: "Velg treffene",
        PickerClearHits: "Fjern treffene",
        PickerOf: (chosen, all) => $"{chosen} av {all}",
        PickerSelectedCodes: count => count == 1 ? "Valgt: 1 kode" : $"Valgt: {count} koder",
        PickerAllUnder: "med alt under",
        PickerOlderChoice: "eldre valg",
        PickerShowInTree: code => $"Vis {code} i treet",
        PickerNotInTree: code => $"{code} vises ikke i treet.",
        PickerBranchError: "Kunne ikke hente kodene under.",
        PickerRetry: "Prøv igjen",
        PickerRetryFor: code => $"Prøv igjen for {code}",
        PickerLevelCut: (level, whole) => $"{level} har for mange koder til at én kan tas ut her. Fjern haken for {whole} og velg kodene du vil ha, for eksempel med søket.",
        CodeSummaryHeading: "Ønskede verdier",
        BrowserListKeptHere: "Listen er lagret bare i denne nettleseren: variablenes koder, navn og hvor de hører hjemme (kilde og datasamling), ingen opplysninger om deg.",
        BrowserListApplication: "Du kan laste ned listen som Excel og legge den ved en søknad om tilgang.",
        BrowserListSignInFor: "Logg inn for å skrive ønskede data og notater, og for å ha flere lister.",
        BrowserListNotKept: "Nettleseren lar ikke listen lagres, så den finnes bare så lenge denne siden er åpen.",
        BrowserListUnavailable: "Listen kan ikke lagres i denne nettleseren nå.",
        BrowserListForeign: "Nettleseren har lagret noe denne versjonen ikke kan lese, så listen finnes bare så lenge denne siden er åpen.",
        BrowserListReadError: "Kunne ikke lese listen i denne nettleseren nå.",
        BrowserListTooLongToShare: "Listen er for lang til å deles som kode. Last den ned i stedet.",
        BrowserListSavedAs: name => $"Lagret som «{name}» i Mine variabellister.",
        BrowserListSavedButStillHere: (name, unsaved) =>
            $"Listen ble lagret i Mine variabellister («{name}»), men den kunne ikke fjernes fra denne nettleseren. Tøm listen når du er logget ut."
            + (unsaved == 0 ? "" : unsaved == 1
                ? " 1 rad kunne ikke lagres. Den finnes bare her og forsvinner når du tømmer listen."
                : $" {unsaved} rader kunne ikke lagres. De finnes bare her og forsvinner når du tømmer listen."),
        BrowserListRefused: (rows, variables) =>
            $"{(rows == 1 ? "1 rad" : $"{rows} rader")} for {(variables == 1 ? "1 variabel" : $"{variables} variabler")} kunne ikke lagres i Mine variabellister, så ingenting ble lagret. Listen ligger fortsatt i denne nettleseren.",
        BrowserListPartlySaved: (name, rows, variables) =>
            $"Lagret som «{name}» i Mine variabellister. {(rows == 1 ? "1 rad" : $"{rows} rader")} for {(variables == 1 ? "1 variabel" : $"{variables} variabler")} kunne ikke lagres og ligger fortsatt i denne nettleseren.",
        RemoveRefusedFromBrowser: rows => rows == 1 ? "Fjern denne raden" : "Fjern disse radene",
        BrowserListRefusedRemoved: (rows, rest) =>
            (rows == 1 ? "Raden er fjernet fra denne nettleseren." : "Radene er fjernet fra denne nettleseren.")
            + (rest == 0 ? "" : rest == 1 ? " Raden som er igjen, kan lagres som ny liste i Mine variabellister." : $" De {rest} radene som er igjen, kan lagres som ny liste i Mine variabellister."),
        BrowserListRefusedNotRemoved: "Kunne ikke fjerne radene fra denne nettleseren nå.",
        BrowserListRowNotRemoved: "Kunne ikke fjerne raden fra denne nettleseren nå.",
        BrowserListFull: max => $"Listen kan ha høyst {max} rader. Fjern noen før du legger til flere.",
        ListLimitReached: max => $"Du kan ha høyst {max.ToString("#,0", NorwegianGrouping)} lister. Slett en liste før du lager en ny.",
        RowLimitReached: max => $"Listene dine kan til sammen ha høyst {max.ToString("#,0", NorwegianGrouping)} rader. Fjern noen før du legger til flere.",
        ClearBrowserList: "Tøm listen",
        ConfirmClearBrowserList: "Fjerne alle variabler fra listen i denne nettleseren? Det kan ikke angres.",
        BrowserListWaiting: rows => rows == 1
            ? "Denne nettleseren har en liste fra før du logget inn, med 1 rad. Lagrer du den i Mine variabellister, blir den en ny liste der."
            : $"Denne nettleseren har en liste fra før du logget inn, med {rows} rader. Lagrer du den i Mine variabellister, blir den en ny liste der.",
        CarryBrowserListOver: "Lagre i Mine variabellister",
        CarryBrowserListOverError: "Kunne ikke lagre listen i Mine variabellister nå. Den ligger fortsatt i denne nettleseren.",
        CarryBrowserListOverAlreadySaving: "Listen lagres allerede i Mine variabellister, fra en annen fane eller et annet sted på siden. Den ligger i denne nettleseren til det er gjort. Prøv igjen om litt hvis den ikke forsvinner herfra.",
        ImportReportHeading: count => count switch
        {
            0 => "Importert fra den gamle listen: noe ble ikke tatt med",
            1 => "Importert fra den gamle listen: 1 variabel ble ikke funnet",
            _ => $"Importert fra den gamle listen: {count} variabler ble ikke funnet"
        },
        ImportReportAdvice: "Søk etter variabelen på navn, eller spør registeret som har dataene.",
        ImportReportAdviceBesideDuplicates: "For variabler som ikke ble funnet: Søk på navn, eller spør registeret som har dataene.",
        ImportReportCodes: (variable, datasamling) => (variable, datasamling) switch
        {
            ({ } v, { } d) => $"{v} i datasamlingen {d}",
            ({ } v, null) => v,
            (null, { } d) => $"Datasamlingen {d}",
            _ => "Uten kode"
        },
        ImportReasonUnknownVariable: "Fant ikke variabelen i katalogen",
        ImportReasonUnknownDatasamling: "Datasamlingen hører ikke til variabelen",
        ImportReasonAmbiguous: "Koden passer til flere variabler",
        ImportReasonDuplicate: (note, desiredData) => (note, desiredData) switch
        {
            (true, true) => "Variabelen er allerede på listen. Notatet og ønskede data fra denne raden er tatt vare på her.",
            (true, false) => "Variabelen er allerede på listen. Notatet fra denne raden er tatt vare på her.",
            (false, true) => "Variabelen er allerede på listen. Ønskede data fra denne raden er tatt vare på her.",
            _ => "Variabelen er allerede på listen."
        },
        ImportNoteLabel: "Notat",
        ImportDesiredDataLabel: "Ønskede data",
        ImportNoteLeftOff: "Notatet ble ikke med",
        ImportDesiredDataLeftOff: "Ønskede data ble ikke med",
        ImportDuplicateDesiredDataLeftOff: "Noen av de ønskede dataene fra denne raden kan mangle. Sjekk variabelen på listen.",
        ImportSkippedLead: count => count == 1
            ? "For 1 variabel ble notater, ønskede data eller noen av kodene ikke tatt med:"
            : $"For {count} variabler ble notater, ønskede data eller noen av kodene ikke tatt med:",
        ImportSkippedFields: (note, desiredData, codes) => Listed(
            "og", note ? "notatet" : null, desiredData ? "ønskede data" : null, codes ? "noen av kodene" : null),
        ImportSkippedElsewhere: count => count == 1
            ? "1 variabel til, som ikke står på denne siden"
            : $"{count} variabler til, som ikke står på denne siden",
        ImportRemoveEntry: "Fjern",
        ImportEntryPlace: place => $"nr. {place}",
        ImportHide: "Skjul");

    private static readonly Texts En = new(
        Title: "Variable explorer",
        SearchLabel: "Search variables",
        SearchPlaceholder: "Search by name, code, description or data source",
        SearchButton: "Search",
        Loading: "Loading variables …",
        ListsLoading: "Loading your variable lists …",
        RetryLists: "Try again",
        RetryListsName: "Try again to load the lists",
        FiltersLoading: "Loading filters …",
        FiltersUpdating: "Updating the filters …",
        DataTypeLoading: "Loading …",
        Error: "Could not load variables right now. Please try again shortly.",
        RateLimitError: "You have made too many requests. Please wait a little before trying again.",
        Retrying: "Trying again …",
        RetrySearch: "Try the search again",
        LinkLookupError: "Could not load what the link points to right now. Please try again shortly.",
        RetryLinkLookup: "Try the link again",
        NotSpecified: "Not specified",
        NoValue: "None",
        SortDefault: "Default",
        BackToVariables: "Back to variables",
        ShowKildeVariables: "Show only variables from this data source",
        ShowDatasamlingVariables: "Show only variables from this data collection",
        ShowDelkildeVariables: "Show only variables from this sub-source",
        ShowVariabelgruppeVariables: "Show the variables in the variable group",
        ViewDatasamlingKilde: "View the data source",
        ViewVariables: "View variables",
        Ongoing: "Ongoing",
        FieldKildePath: "Source path",
        FieldDataPeriod: "Data period",
        DatasamlingCountCrumb: count => count == 1 ? "1 data collection" : $"{count} data collections",
        TabData: "Data",
        TabDetails: "Details",
        ColumnPanel: "Open variable",
        FieldLatestYearSet: "Latest year set",
        TabSearchResults: "Search results",
        TabVariableList: "Variable list",
        GroupPlacement: "Placement",
        ColumnVariable: "Name",
        Columns: "Columns",
        FieldDataType: "Data type",
        FieldStatus: "Status",
        FieldCode: "Code",
        FieldSource: "Source",
        FieldDataCollection: "Data collection",
        FieldVariableGroup: "Variable group",
        FieldDescription: "Description",
        KodeverkUnnamed: "Unnamed",
        NoKodeverkOrStatistics: "No code systems or statistics registered",
        ShowCodes: "Show codes",
        HideCodes: "Hide codes",
        ShowAllCodes: count => $"Show all ({count})",
        CodesLoading: "Loading codes …",
        CodesError: "Could not load the codes right now. Please try again shortly.",
        NoCodes: "No code values available",
        CodesTooMany: count => $"The code list has {count} codes, too many to show here.",
        ColumnCodeValue: "Value",
        ColumnCodeName: "Name",
        ColumnValidFrom: "Valid from",
        ColumnValidTo: "Valid to",
        DetailLoading: "Loading details …",
        DetailError: "Could not load the details right now. Please try again shortly.",
        DetailMissing: "No details were found for this variable.",
        Kildekodeverk: "Source code system",
        ShowKilde: "Show data source",
        HideKilde: "Hide data source",
        ShowDelkilde: "Show sub-source",
        HideDelkilde: "Hide sub-source",
        ShowDatasamling: "Show data collection",
        HideDatasamling: "Hide data collection",
        KildeLoading: "Loading the data source …",
        DatasamlingLoading: "Loading the data collection …",
        DelkildeLoading: "Loading the sub-source …",
        KildeError: "Could not load the data source right now. Please try again shortly.",
        DatasamlingError: "Could not load the data collection right now. Please try again shortly.",
        DelkildeError: "Could not load the sub-source right now. Please try again shortly.",
        KildeMissing: "No details were found for this data source.",
        DatasamlingMissing: "No details were found for this data collection.",
        DelkildeMissing: "No details were found for this sub-source.",
        FieldLegalBasis: "Legal basis",
        FieldDataController: "Data controller",
        AccessViaHelsedata: "Your application is handled by Helsedataservice. Read the application guide before you apply.",
        AccessViaHelsedataFrom: "Your application is handled by Helsedataservice. The data itself comes from {0}. Read the application guide before you apply.",
        AccessApply: "Apply for access",
        AccessGuidePersonal: "Guide for personally identifiable data",
        AccessGuideAnonymous: "Guide for anonymous, aggregated data",
        AccessDirect: "You apply for access directly to {0}. See the registry's own page for requirements and how to apply.",
        AccessDirectByEmail: "You apply for access directly to {0}. Send your application to {1}.",
        AccessDirectWebsite: "You apply for access directly to {0}. See the registry's website for how to apply.",
        AccessApplyToRegistry: "Apply to the registry",
        AccessSendEmail: "Send e-mail",
        AccessOpenData: "Published statistics from {0} are openly available, without an application.",
        AccessSeeOpenData: "See open data",
        AccessOpenDataNoLink: "Published statistics from {0} are openly available, without an application. We don't have a direct link to the statistics",
        AccessOpenDataHomepage: ", but the website is {1}.",
        FieldDataProcessor: "Data processor",
        FieldPlaces: "Spatial coverage",
        FieldPersonIdentification: "Level of personal identification",
        HeroPersonIdentification: "Personal identification",
        FieldValidity: "Validity",
        FieldInclusionCriteria: "Inclusion and exclusion criteria",
        FieldWebsite: "Website",
        FieldDataControllerOrgNumber: "Data controller org. no.",
        FieldDataControllerHerId: "HER-ID data controller",
        FieldDataSourceHerId: "HER-ID data source",
        InheritedFromKilde: "Inherited from the source",
        InheritedFromDelkilde: "Inherited from the sub-source",
        FieldStatisticsType: "Statistics type",
        FieldFrequency: "Frequency",
        FieldCountingUnit: "Counting unit",
        FieldVariableCount: "Number of variables",
        FieldDataCollections: "Number of data collections",
        HeadingContents: "Contents",
        EyebrowDatasamling: "Data collection",
        EyebrowDelkilde: "Sub-source",
        FieldNameOtherLanguage: "Name in Norwegian",
        FieldDescriptionOtherLanguage: "Description in Norwegian",
        EyebrowVariable: "Variable",
        EyebrowInstrument: "Instrument",
        FieldInstruments: "Instruments",
        InstrumentLoading: "Loading the instrument …",
        InstrumentMissing: "No details were found for this instrument.",
        InstrumentError: "Could not load the instrument right now. Please try again shortly.",
        AllVariablesInInstrument: count => count == 1 ? "View 1 variable" : $"View all {count} variables",
        TrailLabel: "Breadcrumb",
        HeadingMetadata: "Metadata",
        HeadingAccess: "Access and responsibility",
        HeadingAboutDatasamling: "About the data collection",
        HeadingSourceInformation: "Source information",
        HeadingStatistics: "Statistics",
        FieldLastUpdated: "Last updated in the catalogue",
        FieldCreatedInMunin: "Created in the catalogue",
        FieldTotalVariables: "Total number of variables",
        CompleteRecordLeadKilde:
            "The sections above are a selection. Below are all the fields the catalogue holds about this "
            + "data source, as they are recorded – apart from fields that hold structured data.",
        CompleteRecordLeadDelkilde:
            "The sections above are a selection. Below are all the fields the catalogue holds about this "
            + "sub-source, as they are recorded – apart from fields that hold structured data.",
        CompleteRecordLeadDatasamling:
            "The sections above are a selection. Below are all the fields the catalogue holds about this "
            + "data collection, as they are recorded – apart from fields that hold structured data.",
        CompleteRecordLeadVariable:
            "The sections above are a selection. Below are all the fields the catalogue holds about this "
            + "variable, as they are recorded – apart from fields that hold structured data.",
        CompleteRecordSummary: "All fields, as they are recorded",
        HeadingDataCollections: "Data collections",
        DataCollectionsPeriodCaption: "Data period: the period this variable has data for in each data collection.",
        FieldName: "Name",
        VariableCountSuffix: "variables",
        FieldKildeName: "Source name",
        FieldKildeShortName: "Short name",
        FieldVariableGroups: "Variable groups",
        FieldYear: "Year",
        FieldMinimum: "Minimum",
        FieldMaximum: "Maximum",
        FieldMean: "Mean",
        FieldStandardDeviation: "Standard deviation",
        StatisticsYearly: "Yearly",
        StatisticsAccumulated: "Accumulated",
        FrequencyLessThanYearly: "Less often than yearly",
        FrequencyYearly: "Yearly",
        FrequencyHalfYearly: "Half-yearly",
        FrequencyEveryFourMonths: "Every four months",
        FrequencyQuarterly: "Quarterly",
        FrequencyMonthly: "Monthly",
        FrequencyWeekly: "Weekly",
        FrequencyDaily: "Daily",
        FrequencyMoreThanDaily: "More often than daily",
        ColumnCategory: "Category",
        ColumnShareOfValid: "% of valid",
        ColumnCount: "Count",
        ColumnLastUpdated: "Last updated",
        ShareOfValid: share => $"{share.ToString("0.#", CatalogueProperties.Formatting("en-GB"))} %",
        FrequencyCaption: yearSet => string.IsNullOrWhiteSpace(yearSet)
            ? "Distribution of valid values"
            : $"Distribution of valid values ({yearSet})",
        CaseCount: count => count.ToString("N0", CatalogueProperties.Culture(ReaderLanguage.English)),
        CoverageValid: "valid",
        CoverageMissing: missing => $"{missing} missing",
        CoverageShare: share => $"{share}% coverage",
        CoverageBarLabel: (valid, missing, share) => $"Coverage {share}%: {valid} valid, {missing} missing",
        FigureMinimum: "Min",
        FigureMedian: "Median",
        FigureMaximum: "Max",
        FigureMean: "Mean",
        SuppressedCategories: "Statistical disclosure control: categories not summarised",
        SuppressedDescriptiveStatistics: "Statistical disclosure control: descriptive statistics not given",
        StatisticsFromOlderYearSet: yearSet => $"The statistics are from year set {yearSet}, the latest with any recorded.",
        ShowWholeVariable: "Show the whole variable",
        ExpandVariableDetail: name => $"Show details for {name}",
        CollapseVariableDetail: name => $"Hide details for {name}",
        ColumnActions: "Actions",
        SaveToList: "Save to list",
        RemoveFromList: "Remove from list",
        SavingToList: "Saving …",
        RemovingFromList: "Removing …",
        SavingAllResults: "Saving the variables …",
        FirstListName: "My variable list",
        SaveError: "Could not save just now. Try again shortly.",
        SignInRequiredError: "You are not signed in. Sign in to save to the list.",
        SaveAllResults: "Save these variables",
        SavedAllResults: "Saved",
        ConfirmSaveAll: count => $"Save all {count} variables to the list?",
        ConfirmSaveAllYes: "Yes, save them",
        ConfirmSaveAllNo: "No",
        SaveAllTooMany: max => $"Narrow the result to at most {max} variables to save them together.",
        SavedAllStatus: (count, list) => count switch
        {
            null => $"The variables are saved to {list}.",
            0 => $"All the variables were already in {list}.",
            1 => $"1 variable saved to {list}.",
            _ => $"{count} variables saved to {list}.",
        },
        SavedInList: list => $"Saved to list {list}",
        NothingToSave: "The search no longer has any variables to save.",
        MyListsHeading: "My variable lists",
        ChooseList: "Choose list",
        NewListName: "Name of new list",
        CreateList: "Create list",
        NoListsYet: "You have no variable lists yet.",
        EmptyListHint: "Find variables in the variable explorer and choose «Save to list».",
        GoToSearch: "Go to the variable explorer",
        EmptyList: "This list is empty.",
        RemoveFromThisList: "Remove",
        ListLoadError: "Could not fetch the list just now. Try again shortly.",
        AddNewList: "Add new list",
        NewListNamePlaceholder: "E.g. Project ABC",
        CreatingList: "Creating …",
        CancelNameForm: "Cancel",
        ListCreated: "The list has been created.",
        ListRenamed: name => $"The list is now called “{name}”.",
        ListCopied: name => $"The copy “{name}” has been created and is shown now.",
        ListDeleted: name => $"The list “{name}” has been deleted.",
        RemovedFromList: name => $"{name} has been removed from the list.",
        ListRowsLoading: "Loading the variables in the list …",
        NoKilderInList: "No sources in the list yet.",
        NoVariablesForTheseKilder: "No variables from the selected sources.",
        ListVariableCount: count => count == 1 ? "1 variable" : $"{count} variables",
        ListPickerSearch: "Search your lists",
        ListPickerSort: "Sort",
        ListPickerSortName: "A–Z",
        ListPickerSortCreated: "Created",
        ListPickerLists: "Lists",
        ListPickerRecent: "Recently used",
        ListPickerAllByName: "All lists, A–Z",
        ListPickerAllByCreated: "All lists, newest first",
        ListPickerCreated: day => $"created {day}",
        ListPickerImported: "Imported",
        ListPickerCount: (count, byName) => $"{count} lists, sorted {(byName ? "A–Z" : "newest first")}",
        ListPickerMatches: (matches, count) => matches == 1 ? $"1 of {count} lists matches" : $"{matches} of {count} lists match",
        ListPickerNoMatch: "No lists match",
        ListPickerFound: "Matches",
        ListVariablesInRows: (variables, rows) =>
            $"{(variables == 1 ? "1 variable" : $"{variables} variables")} ({(rows == 1 ? "1 row" : $"{rows} rows")})",
        ListLastModified: day => $"Last modified: {day}",
        ListKildeCount: count => count == 1 ? "from 1 source" : $"from {count} sources",
        FieldDesiredData: "Desired data",
        DesiredDataError: "Could not save the desired data just now. Try again shortly.",
        FieldKodeverk: "Kodeverk",
        FieldStatistics: "Statistics",
        FlagYes: "Yes",
        FlagNo: "No",
        DesiredDataTooLong: maxLength =>
            $"Other wishes for the data must be {maxLength} characters or fewer. Your text has not been saved.",
        DesiredDataFieldTooLong: maxLength =>
            $"Desired data must be {maxLength} characters or fewer. Your text has not been saved.",
        DesiredDataHint: "Say which code values you want to apply for",
        DesiredDataNote: "Other wishes for the data (optional)",
        TabNotes: "My notes",
        NotesLabel: "Your notes",
        NotesTooLong: maxLength => $"Notes must be {maxLength} characters or fewer. Your text has not been saved.",
        NotesError: "Could not save the notes just now. Try again shortly.",
        HasNotesMark: "Has notes",
        EndedVariablesMark: "Ended variables",
        EndedSectionIntro: "These variables have ended in the catalogue. They are not counted in the list and are left out when you download it, but they come along when you copy it.",
        EndedPagination: "Pages of ended variables",
        EmptyExceptEnded: "This list has no variables apart from the ended ones.",
        NoVariablesForTheseKilderExceptEnded: "No variables from the chosen sources apart from the ended ones.",
        EndedLoadError: "Could not fetch the list's ended variables just now. Try again shortly.",
        RenameListName: "New name for the list",
        RenameList: "Rename",
        SaveListName: "Save the name",
        SavingListName: "Saving …",
        DeleteList: "Delete the list",
        ConfirmDeleteList: "Delete this list? What is under Desired data and Your notes is deleted too. It cannot be undone.",
        ConfirmDeleteYes: "Yes, delete the list",
        ConfirmDeleteNo: "Cancel",
        ListActionError: "Could not change the list just now. Try again shortly.",
        ShareList: "Share list",
        ListIsEmpty: "The list is empty",
        ShareCodeLabel: "Share code",
        ShareLinkLabel: "Link to the list",
        ShareByEmail: "Send the code by email",
        ShareByEmailHint: hasLink => hasLink
            ? "Opens your mail program. If you use webmail, copy the share code or the link above instead."
            : "Opens your mail program. If you use webmail, copy the share code above instead.",
        ShareMailSubject: name => $"Shared variable list: {name}",
        ShareMailBody: (code, link) => link is null
            ? $"Open the list with the share code {code}. The code works for up to 90 days."
            : $"Open the list with the share code {code}, or with this link: {link} The code works for up to 90 days.",
        ShareValidity: "The code stops working if you delete the list, and after 90 days at the latest.",
        ShareContents: "Whoever opens the list sees it as it was when the code was made: its name, the variables and the values you had chosen under Desired data. What you have written there and Your notes are not shared, and what you change later is not shown.",
        BrowserShareValidity: "The code works for 90 days, even if you empty the list here. It cannot be withdrawn.",
        ShareError: "Could not share the list just now. Try again shortly.",
        ShareVariable: "Share variable",
        CopyVariableLink: "Copy link",
        VariableLinkCopied: "The link is copied.",
        VariableLinkNotCopied: "The browser did not allow copying. Copy the link below.",
        VariableLinkLabel: "Link to the variable",
        SendVariableByEmail: "Send by email",
        SendByEmailHint: "Opens your mail program. If you use webmail, copy the link instead.",
        ShareVariableMailSubject: name => $"Variable: {name}",
        ShareVariableMailBody: (name, link) => $"{name}: {link}",
        OpenSharedList: "Open shared list",
        SharedListCodeLabel: "Share code of the list to open",
        OpenSharedListSubmit: "Open the list",
        SharedListEyebrow: "Shared list",
        SaveSharedList: "Save as my list",
        SaveSharedListName: "Name of your copy of the list",
        SaveSharedListLeavesValues: "Your list gets the variables, but not what is under Desired values.",
        SaveSharedListSubmit: "Save the list",
        CloseSharedList: "Close shared list",
        CloseMenu: "Close",
        SignInToSaveSharedList: "Sign in to save the list as your own.",
        SharedListNotFound: code => $"No shared list was found with the code {code}. A code works for up to 90 days, and stops working if the list is deleted.",
        SharedListError: "Could not open the shared list just now. Try again shortly.",
        ListNameRequired: "Enter a name for the list.",
        ListNameTooLong: "The name can be at most 200 characters.",
        ListNameTaken: "You already have a list with this name. Choose another name.",
        CopyList: "Copy list",
        CopyListName: "Name of the copy",
        CopyListSubmit: "Copy the list",
        DefaultCopyName: name => $"{name} - copy",
        CopyListLeavesDesiredData: "The copy gets the variables, but not what is under Desired data and Your notes.",
        CopyIncomplete: "The copy is incomplete: not every variable was copied. The list below shows what was.",
        CopyIncompleteElsewhere: name => $"The copy “{name}” is incomplete: not every variable was copied.",
        EmptyListAction: "Empty list",
        MoreActions: "More options",
        ConfirmEmptyList: "Remove every variable from this list? What is under Desired data and Your notes is deleted too. It cannot be undone.",
        ConfirmEmptyYes: "Yes, empty the list",
        ConfirmEmptyNo: "No",
        VariableNoLongerAvailable: "The variable is no longer available",
        DownloadList: "Download",
        DownloadXlsx: "Excel",
        DownloadCsv: "CSV",
        DownloadXlsxHint: ".xlsx",
        DownloadCsvHint: ".csv",
        IncludeKodeverk: "Include codebooks",
        DownloadError: "Could not download just now. Try again shortly.",
        Downloading: "Downloading …",
        DownloadingXlsx: "Downloading Excel …",
        DownloadingCsv: "Downloading CSV …",
        DownloadDone: "The download is ready.",
        DownloadSelection: "Download selection",
        DownloadSelectionLarge: count => $"The selection has {count} hits. The download may take a while.",
        HeadingKodeverk: "Code lists",
        HeadingVersionHistory: "Version history",
        VersionUnnamed: "Version without a name",
        VersionCurrent: "Current",
        VersionActive: "Active",
        VersionHistorical: "Historical",
        FieldValidFrom: "Valid from",
        FieldValidTo: "Valid to",
        PersonIdentificationNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["directlyIdentifiable"] = "Directly identifiable",
            ["indirectlyIdentifiable"] = "Indirectly identifiable",
            ["pseudonymous"] = "Pseudonymised",
            ["deIdentified"] = "De-identified",
            ["anonymous"] = "Anonymous"
        },
        LanguageNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["no"] = "Norwegian",
            ["en"] = "English"
        },
        FiltersTitle: "Narrow the results",
        ClearFilters: "Clear all filters",
        ActiveFiltersTitle: "Active filters",
        RemoveFilter: value => $"Remove the filter {value}",
        FilterInFacet: (facet, value) => $"{facet}: {value}",
        AdvancedSearch: "Advanced search",
        AdvancedSearchCount: count => $"Advanced search ({count})",
        AdvancedSearchAllMustHold: "Every condition must hold. The facets you have chosen apply as well.",
        AdvancedSearchUnavailable: "Advanced search is not available right now. Try again later.",
        ConditionLegend: number => $"Condition {number}",
        ConditionField: "Field",
        ConditionOperator: "Operator",
        ConditionValue: "Value",
        ConditionFrom: "From",
        ConditionTo: "To",
        AddCondition: "Add condition",
        RemoveCondition: number => $"Remove condition {number}",
        ResetConditions: "Reset",
        ShowConditionHits: "Show results",
        EditAdvancedSearch: "Edit advanced search",
        ConditionDateInvalid: "Enter a valid date.",
        ConditionRangeInvalid: "Enter two valid dates, the first no later than the second.",
        ConditionText: (field, op, value) => $"{field} {op} {value}",
        QuotedConditionValue: value => $"“{value}”",
        ConditionFieldNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["navn"] = "Name",
            ["kode"] = "Code",
            ["beskrivelse"] = "Description",
            ["tilhorighet"] = "Source, data collection or variable group",
            ["tilgangsniva"] = "Access level",
            ["personidentifikasjon"] = "Degree of personal identification",
            ["gyldigFra"] = "Valid from",
            ["mesh"] = "Subject heading (MeSH)"
        },
        ConditionOperatorNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["inneholder"] = "contains",
            ["erLik"] = "is",
            ["begynnerMed"] = "starts with",
            ["inneholderIkke"] = "does not contain",
            ["mellom"] = "between",
            ["for"] = "before",
            ["etter"] = "after",
            ["erEnAv"] = "is one of",
            ["erIkkeEnAv"] = "is not one of",
            ["harAlle"] = "has all of"
        },
        MeshSearchLabel: "Search for a subject heading",
        MeshSearchHint: "Enter the start of a name, at least two characters, or a MeSH ID such as D003920. A subject heading also finds what has a narrower one.",
        MeshSearchButton: "Search",
        MeshSearchTooShort: "Enter at least two characters.",
        MeshSearchHits: count => count switch
        {
            0 => "No subject heading matches.",
            1 => "1 subject heading matches.",
            _ => $"{count} subject headings match.",
        },
        MeshSearchCut: shown => $"Showing the first {shown} matching subject headings. Type more to narrow them down.",
        MeshSearching: "Searching …",
        MeshPickNone: "Search for and choose at least one subject heading, or remove the condition.",
        MeshSearchFailed: "Could not search the subject headings right now. Try again.",
        MeshTermsLegend: "Subject headings",
        MeshTermLimit: max => $"You can choose at most {max} subject headings.",
        MeshTooManyTerms: max => $"Advanced search can hold at most {max} different subject headings in all.",
        MeshAttribution: "MeSH (Medical Subject Headings) is from the U.S. National Library of Medicine. The Norwegian translation is from Helsebiblioteket (2019 edition).",
        ExpandAllFacets: "Expand all",
        CollapseAllFacets: "Collapse all",
        LevelLines: "Level lines",
        NodeIcons: "Icons",
        IconLegend: "Icon legend",
        ExpandBranch: "Show the levels under",
        CollapseBranch: "Hide the levels under",
        FacetsExpanded: "All groups expanded.",
        FacetsCollapsed: "All groups collapsed.",
        FilterError: "Could not refresh the filters right now. The counts may be out of date.",
        RetryFilters: "Try the filters again",
        FacetKildeType: "Type of data source",
        FacetFilter: "Ready-made selections",
        FacetDataType: "Data type",
        FacetHelsefagligKodeverk: "Clinical code system",
        FacetAdministrativtKodeverk: "Administrative code system",
        FacetInstrument: "Instrument",
        FacetOther: "Other options",
        HasKildekodeverk: "Has source code system",
        IncludeHistorical: ShowHistoricalEn,
        NoVariabelgrupper: "Select a data source to see variable groups.",
        FieldDelkilde: "Sub-source",
        HierarchyTrail: "Selected hierarchy",
        KildeTypeNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sentraltHelseregister"] = "Central health registry",
            ["nasjonaltMedisinskKvalitetsregister"] = "National medical quality registry",
            ["annetMedisinskKvalitetsregister"] = "Other medical quality registry",
            ["befolkningsbasertHelseundersokelse"] = "Population-based health survey",
            ["biobank"] = "Biobank",
            ["annenDatakilde"] = "Other data source",
            ["forskningsprosjekt"] = "Research project",
            ["manueltOpprettet"] = "Manually created"
        },
        KildeTypeBadges: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["biobank"] = "Biobank"
        },
        Ascending: AscendingEn,
        Descending: DescendingEn,
        Pagination: "Pagination",
        SkipToPagination: "Skip to pagination",
        Previous: "Previous",
        Next: "Next",
        PreviousLabel: "Previous page",
        NextLabel: "Next page",
        VariablesPerPage: "Variables per page",
        GoToPageLabel: page => $"Go to page {page}",
        CurrentPageLabel: page => $"Showing page {page}",
        ResultSummary: (from, to, total, search, filters, field, direction) =>
        {
            var count = total == 1 ? "1 variable" : $"{total} variables";
            var found = from <= 1 && to >= total
                ? $"{count} found"
                : $"Showing {from}–{to} of {count} found";
            var forSearch = search is null ? "" : $" for “{search}”";
            var narrowed = filters switch
            {
                0 => "",
                1 => ", narrowed by 1 filter",
                _ => $", narrowed by {filters} filters"
            };
            return $"{found}{forSearch}{narrowed}, sorted by {field}, {direction}";
        },
        CrumbMore: (text, others) => $"{text} (+{others})",
        CrumbLabel: text => $"{text} – narrow to this level",
        NoResults: (search, filters, historicalHidden) =>
        {
            var forSearch = search is null ? "No variables matched your search" : $"No variables matched your search for “{search}”";
            var matched = filters == 0 ? $"{forSearch}." : $"{forSearch} with the filters you have chosen.";
            return historicalHidden
                ? $"{matched} Historical variables are not included – turn on “{ShowHistoricalEn}” to see expired ones."
                : matched;
        },
        KildeTitle: "Source explorer",
        KildeSearchLabel: "Search sources",
        KildeSearchPlaceholder: "Search by name, code or short name",
        KildeListLoading: "Loading sources …",
        KildeListError: "Could not load the sources right now. Please try again shortly.",
        RetryKildeList: "Try loading the sources again",
        NoKilder: "No sources have been registered yet.",
        BackToKilder: "Back to the source explorer",
        BackToKilde: "Back to the data source",
        StatusActive: "Active",
        StatusPassive: "Passive",
        ColumnKildetype: "Source type",
        ColumnVariableCount: "Variables",
        ColumnEstablished: "Established",
        ColumnDelkildeCount: "Sub-sources",
        ColumnImported: "Imported",
        ColumnSourceUpdated: "Last modified",
        ColumnKodeverkShare: "Kodeverk %",
        ColumnStatisticsShare: "Statistics %",
        ShareNotMeasured: "not measured",
        ExpandDatasamlinger: name => $"Show data collections for {name}",
        CollapseDatasamlinger: name => $"Hide data collections for {name}",
        ColumnExpand: "Show data collections",
        DatasamlingerFor: name => $"Data collections for {name}",
        DatasamlingerLoaded: count => count == 1 ? "1 data collection" : $"{count} data collections",
        NoDatasamlinger: "No data collections recorded",
        AllVariablesForKilde: name => $"Show all variables in {name}",
        ClearSearch: "Clear search",
        ShowAllMatches: "Show all matches",
        LinkedDatasamlingNotFound: "The data collection the link pointed to was not found. The variable is shown in its main data collection.",
        SelectAllKilder: "Select all visible sources",
        ClearSelection: "Clear selection",
        ExploreVariables: "Explore variables for this selection",
        ExploreAllVariables: "Explore all variables",
        ExploreFilteredVariables: "Explore variables for these results",
        SelectDatasamlingColumn: "Select",
        SelectDatasamling: name => $"Select {name}",
        MarkedDatasamlingCount: count =>
            count == 1 ? "1 data collection marked" : $"{count} data collections marked",
        SelectedDatasamlingCount: count =>
            count == 1 ? "1 data collection selected" : $"{count} data collections selected",
        MixedSelectionNote:
            "Variables that belong to no data collection are left out of this selection.",
        KilderWithoutDatasamlinger: names =>
            $"These sources hold no data collections and add nothing to the selection: {names}.",
        SelectionDatasamlingerError:
            "Could not load the data collections for every source you have selected.",
        RetrySelectionDatasamlinger: "Try loading the data collections again",
        SelectionTooLarge: "This selection is too large to explore at once. Remove some sources or data collections.",
        FilteredTooLarge: "Too many sources match to explore at once. Narrow the search or the filters.",
        FacetCategory: "Category",
        FacetDataCategory: "Data category (EHDS)",
        FacetDateFrom: "From",
        FacetDateTo: "To",
        FacetDateInvalid: (min, max) => (min, max) switch
        {
            ({ } from, { } to) => $"Choose a valid date from {from} to {to}, inclusive.",
            ({ } from, null) => $"Choose a valid date on or after {from}.",
            (null, { } to) => $"Choose a valid date on or before {to}.",
            _ => "Choose a valid date."
        },
        FacetAccessLevel: "Access level",
        FacetSearchLabel: heading => $"Search in {heading}",
        FacetSearchPlaceholder: "Search the values",
        FacetSearchNoMatch: "No values match the search",
        FacetNoValuesLeft: "No values left with what is chosen",
        FacetSearchPlaceholderKilder: "Search for a source or data collection",
        VariabelgruppeScopeLimit: max => $"You can select up to {max} variable groups under data collections in the source filter. Remove a selection before adding more.",
        ChosenBelow: count => $"({count} chosen below)",
        ShowMoreFacetValues: hidden => $"Show {hidden} more",
        ShowFewerFacetValues: "Show fewer",
        DescriptionReadMore: "Read more",
        DescriptionShowLess: "Show less",
        CodeLineUpdated: day => $"last updated in the catalogue {day}",
        JumpToVariables: count => count == 1 ? "Show 1 variable" : $"Show {count} variables",
        JumpToDataCollections: count => count == 1 ? "See the data collection" : $"See the {count} data collections",
        FacetChosen: chosen => $"{chosen} selected",
        FacetSize: size => size == 1 ? "1 value" : $"{size} values",
        ShowFilters: "Show narrowing",
        HideFilters: "Hide narrowing",
        HeadingDelkilderAndDataCollections: "Sub-sources and data collections",
        HierarchyLoaded: "The hierarchy has loaded. You can now explore sub-sources, data collections and variable groups.",
        HierarchyLoading: "Loading sub-sources, data collections and variable groups …",
        HierarchyError: "Could not load sub-sources, data collections and variable groups right now.",
        HierarchyEmpty: "No sub-sources, data collections or variable groups are available.",
        HierarchyRetry: "Retry loading the structure",
        HierarchyMetadata: "Descriptions and validity periods",
        OpenDatasamling: "Open",
        OpenDatasamlingNamed: name => $"Open the data collection {name}",
        OpenDelkildeNamed: name => $"Open the sub-source {name}",
        DataCategoryNamed: names => $"Data category: {names}.",
        DataCategoryNames: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PHDR"] = "Population health data registries",
            ["MRMR"] = "Medical and mortality registries",
            ["RMMD"] = "Registries of medicinal products and medical devices",
            ["HPML"] = "Health professionals and licensing",
            ["RPDG"] = "Research population data and cohorts",
            ["RQSH"] = "Research studies and clinical trials",
            ["NRPE"] = "Non-routine published evidence",
            ["EHRS"] = "Electronic health records",
            ["HRAD"] = "Healthcare-related administrative data",
            ["EHCT"] = "Healthcare needs and expenditure",
            ["EINS"] = "Health data from biobanks",
            ["HGPD"] = "Human genetic and genomic data",
            ["PGEH"] = "Proteomic and other omics data",
            ["IDHP"] = "Infectious diseases and human pathogens",
            ["DIOH"] = "Determinants impacting on health",
            ["EMRD"] = "Electronic medical device data",
            ["WELA"] = "Wellness application data",
            ["other"] = "Other"
        },
        HeadingVariables: "Variables",
        AllVariablesInDatasamling: count => count == 1 ? "View 1 variable" : $"View all {count} variables",
        HeadingAccessCriteria: "Criteria for access to data",
        HeadingPrices: "Prices",
        BodyAccessCriteria: "The criteria for access to data from this source, and how to apply for it, "
                        + "are described at helsedata.no.",
        BodyPrices: "The prices for having data from this source released are described at helsedata.no.",
        KildeVariableCount: count => count == 1
            ? "1 published variable in this source."
            : $"{count} published variables in this source.",
        VariablesDescribedHere: "The variables are described here:",
        VariablesAlsoDescribedHere: "The variables are also described here:",
        VariablesInExplorer: "See the variables in the variable explorer",
        VariablesDescribedElsewhere: "Described outside helsedata.no",
        NoVariablesInMunin: "No variables recorded",
        NoDatasamlingerInMunin: "No data collections recorded",
        KildeCount: (shown, total, filters, order, direction) =>
            (shown == 1 ? "1 source" : $"{shown} sources")
            + (shown == total ? "" : $" of {total}")
            + (filters switch
            {
                0 => "",
                1 => ", narrowed by 1 filter",
                _ => $", narrowed by {filters} filters"
            })
            + (order is null
                ? ""
                : $", sorted by {order}, {DirectionWord(direction, AscendingEn, DescendingEn)}"),
        SelectedKildeCount: count => count == 1 ? "1 source selected" : $"{count} sources selected",
        SelectKilde: name => $"Select {name}",
        NoKilderMatch: (search, filters) =>
        {
            if (search is null)
            {
                return "No sources match the filters you have chosen.";
            }

            var forSearch = $"No sources match your search for “{search}”";

            return filters == 0 ? $"{forSearch}." : $"{forSearch} and the filters you have chosen.";
        },
        SignInForVariableLists: "Sign in to create and use your own variable lists.",
        SignInToOpenOwnList: "Sign in to open the variable list this link points to.",
        OwnListNotFound: "The variable list this link points to was not found. It may have been deleted, or belong to another user.",
        ListGone: name => $"The list “{name}” no longer exists. It may have been deleted in another tab.",
        SaveListGone: "The list no longer exists. Try again to save to another list.",
        SharedListHalfSaved: name => $"The list “{name}” was made, but not every variable was added.",
        SharedListAddTheRest: "Try again shortly to add the rest.",
        SharedListRowsRefused: "Trying again does not help.",
        RowsNotSaved: (name, rows, which) =>
            $"The list “{name}” was made, but {(rows == 1 ? "1 row" : $"{rows} rows")} could not be saved in it"
            + (which.Count == 0 ? "." : $": {string.Join(", ", which.Select(w => w.Datasamling is { } d ? $"“{w.Variable}” ({d})" : $"“{w.Variable}”"))}."),
        NoRowSaved: name => $"Nothing in “{name}” could be saved in a new list, so none was made.",
        DatasamlingNotChosen: "Datasamling not chosen",
        ChooseDatasamlingLegend: "Choose datasamling",
        ChooseDatasamlingHint: "This variable was saved before lists told datasamlinger apart, and it is in several. Choose one or more. Your desired data and notes come along.",
        ChooseDatasamlingSave: "Save choice",
        ChooseDatasamlingNone: "Choose at least one datasamling.",
        ChooseDatasamlingError: "Could not save the choice right now. Try again shortly.",
        ChooseDatasamlingNotCopied: "Your desired data and notes could not be brought along to every datasamling you chose. The row stands as before, with its text, codes and notes.",
        ChooseDatasamlingTooLong: max => $"The text or the notes would be over {max} characters together with what one of the datasamlinger already has. The row stands as before. Shorten one of the texts and try again.",
        ChooseDatasamlingUnsaved: "Desired data or notes are not saved, on this row or on a datasamling you chose. The row stands as before. Shorten the text if it is too long, and try again.",
        ChooseDatasamlingBusy: "Another choice is being saved now. Wait a moment before you save this one.",
        ChooseDatasamlingWrittenOver: "The choice is not saved. Something you saved on one of the variable's rows meanwhile may have been replaced. Check the rows and try again.",
        DatasamlingColumnHint: "Datasamling is always shown, because it tells a variable's rows apart.",
        OpensInNewWindow: "(opens in a new window)",
        PickerOpen: "Choose from the code list",
        PickerHeading: "Desired values",
        PickerTabsLabel: "Code lists on the variable",
        PickerSearchLabel: "Search by code or name",
        PickerSearchHint: "For example «diabetes» or «E1»",
        PickerHits: count => count == 1 ? "1 result" : $"{count} results",
        PickerTreeHeading: "Browse the code list",
        PickerWithAllUnder: code => $"{code} with everything under it",
        PickerExpired: year => year is { } y ? $"expired {y}" : "expired",
        PickerChosen: "Chosen",
        PickerRemove: choice => $"Remove {choice}",
        PickerChoiceCount: (count, max) => $"{count} of {max} choices",
        PickerShowAllChosen: count => $"Show all {count} chosen",
        PickerShowFewerChosen: "Show fewer",
        PickerCodeCount: count => count == 1 ? "1 code" : $"{count} codes",
        PickerFull: max => $"You have chosen {max}, the most one variable can have.",
        PickerLeftOut: max => $"There was no room for all the codes you chose, and nothing has been saved. One variable can have at most {max}. Choose the codes you want, and save again.",
        PickerLoading: "Fetching codes …",
        PickerLoadError: "Could not fetch the code list now. Try again shortly.",
        PickerSave: "Save",
        PickerCancel: "Cancel",
        PickerSaved: "Saved",
        PickerListUnavailable: "The code list cannot be read now, so the choices were not saved. Try again shortly.",
        PickerInvalid: choice => $"{choice} is not in the code list. Remove it and save again.",
        PickerLeftList: choice => $"{choice} is no longer in the code list. Remove it.",
        PickerTooMany: max => $"At most {max} choices per variable.",
        PickerOverFromImport: (max, count) => $"Choose at most {max} codes; this item has {count} from the import. Remove some before you save.",
        PickerShowingHits: (shown, total) => $"Showing {shown} of {total}. Narrow the search.",
        PickerShowingLevel: (shown, total) => $"Showing {shown} of {total}. Search to find the rest.",
        PickerChooseHits: "Choose the results",
        PickerClearHits: "Clear the results",
        PickerOf: (chosen, all) => $"{chosen} of {all}",
        PickerSelectedCodes: count => count == 1 ? "Chosen: 1 code" : $"Chosen: {count} codes",
        PickerAllUnder: "with everything under it",
        PickerOlderChoice: "earlier choice",
        PickerShowInTree: code => $"Show {code} in the tree",
        PickerNotInTree: code => $"{code} is not shown in the tree.",
        PickerBranchError: "Could not fetch the codes under it.",
        PickerRetry: "Try again",
        PickerRetryFor: code => $"Try again for {code}",
        PickerLevelCut: (level, whole) => $"{level} has too many codes to leave one out here. Untick {whole} and choose the codes you want, for example with the search.",
        CodeSummaryHeading: "Desired values",
        BrowserListKeptHere: "The list is stored only in this browser: the variables' codes, names and where they belong (source and data collection), nothing about you.",
        BrowserListApplication: "You can download the list as Excel and attach it to an application for access.",
        BrowserListSignInFor: "Sign in to write desired data and notes, and to keep several lists.",
        BrowserListNotKept: "This browser does not let the list be stored, so it lasts only while this page is open.",
        BrowserListUnavailable: "The list cannot be kept in this browser just now.",
        BrowserListForeign: "This browser holds something this version cannot read, so the list lasts only while this page is open.",
        BrowserListReadError: "Could not read the list in this browser just now.",
        BrowserListTooLongToShare: "The list is too long to share as a code. Download it instead.",
        BrowserListSavedAs: name => $"Saved as «{name}» in My variable lists.",
        BrowserListSavedButStillHere: (name, unsaved) =>
            $"The list was saved in My variable lists («{name}»), but it could not be removed from this browser. Empty the list when you are signed out."
            + (unsaved == 0 ? "" : unsaved == 1
                ? " 1 row could not be saved. It is only here and goes when you empty the list."
                : $" {unsaved} rows could not be saved. They are only here and go when you empty the list."),
        BrowserListRefused: (rows, variables) =>
            $"{(rows == 1 ? "1 row" : $"{rows} rows")} for {(variables == 1 ? "1 variable" : $"{variables} variables")} could not be saved in My variable lists, so nothing was saved. The list is still in this browser.",
        BrowserListPartlySaved: (name, rows, variables) =>
            $"Saved as «{name}» in My variable lists. {(rows == 1 ? "1 row" : $"{rows} rows")} for {(variables == 1 ? "1 variable" : $"{variables} variables")} could not be saved and {(rows == 1 ? "is" : "are")} still in this browser.",
        RemoveRefusedFromBrowser: rows => rows == 1 ? "Remove this row" : "Remove these rows",
        BrowserListRefusedRemoved: (rows, rest) =>
            (rows == 1 ? "The row is removed from this browser." : "The rows are removed from this browser.")
            + (rest == 0 ? "" : rest == 1 ? " The row that is left can be saved as a new list in My variable lists." : $" The {rest} rows that are left can be saved as a new list in My variable lists."),
        BrowserListRefusedNotRemoved: "Could not remove the rows from this browser just now.",
        BrowserListRowNotRemoved: "Could not remove the row from this browser just now.",
        BrowserListFull: max => $"The list can hold at most {max} rows. Remove some before adding more.",
        ListLimitReached: max => $"You can have at most {max.ToString("#,0", CultureInfo.InvariantCulture)} lists. Delete a list before you make a new one.",
        RowLimitReached: max => $"Your lists can hold at most {max.ToString("#,0", CultureInfo.InvariantCulture)} rows together. Remove some before you add more.",
        ClearBrowserList: "Empty the list",
        ConfirmClearBrowserList: "Remove every variable from the list in this browser? It cannot be undone.",
        BrowserListWaiting: rows => rows == 1
            ? "This browser holds a list from before you signed in, with 1 row. Saved to My variable lists, it becomes a new list there."
            : $"This browser holds a list from before you signed in, with {rows} rows. Saved to My variable lists, it becomes a new list there.",
        CarryBrowserListOver: "Save to My variable lists",
        CarryBrowserListOverError: "Could not save the list to My variable lists just now. It is still in this browser.",
        CarryBrowserListOverAlreadySaving: "The list is already being saved to My variable lists, from another tab or elsewhere on the page. It stays in this browser until that is done. Try again in a moment if it does not leave here.",
        ImportReportHeading: count => count switch
        {
            0 => "Imported from the old list: some of it was not brought over",
            1 => "Imported from the old list: 1 variable was not found",
            _ => $"Imported from the old list: {count} variables were not found"
        },
        ImportReportAdvice: "Search for the variable by name, or ask the registry that holds the data.",
        ImportReportAdviceBesideDuplicates: "For variables that were not found: search by name, or ask the registry that holds the data.",
        ImportReportCodes: (variable, datasamling) => (variable, datasamling) switch
        {
            ({ } v, { } d) => $"{v} in datasamling {d}",
            ({ } v, null) => v,
            (null, { } d) => $"Datasamling {d}",
            _ => "No code"
        },
        ImportReasonUnknownVariable: "The variable was not found in the catalogue",
        ImportReasonUnknownDatasamling: "The datasamling does not belong to the variable",
        ImportReasonAmbiguous: "The code fits more than one variable",
        ImportReasonDuplicate: (note, desiredData) => (note, desiredData) switch
        {
            (true, true) => "The variable is already on the list. The note and desired data from this row are kept here.",
            (true, false) => "The variable is already on the list. The note from this row is kept here.",
            (false, true) => "The variable is already on the list. The desired data from this row is kept here.",
            _ => "The variable is already on the list."
        },
        ImportNoteLabel: "Note",
        ImportDesiredDataLabel: "Desired data",
        ImportNoteLeftOff: "The note was not brought over",
        ImportDesiredDataLeftOff: "The desired data was not brought over",
        ImportDuplicateDesiredDataLeftOff: "Some of the desired data from this row may be missing. Check the variable on the list.",
        ImportSkippedLead: count => count == 1
            ? "For 1 variable the notes, the desired data or some of the codes were not brought over:"
            : $"For {count} variables the notes, the desired data or some of the codes were not brought over:",
        ImportSkippedFields: (note, desiredData, codes) => Listed(
            "and", note ? "the note" : null, desiredData ? "the desired data" : null, codes ? "some of the codes" : null),
        ImportSkippedElsewhere: count => count == 1
            ? "1 more variable, not on this page"
            : $"{count} more variables, not on this page",
        ImportRemoveEntry: "Remove",
        ImportEntryPlace: place => $"no. {place}",
        ImportHide: "Hide")
    {
        Reader = ReaderLanguage.English,
    };

    /// <summary>The words for a reader, defaulting to Norwegian for anything that is not English.</summary>
    /// <remarks>
    /// Norwegian rather than a throw for an unrecognised token: the catalogue is Norwegian and the
    /// readers are, so falling back to it leaves a page someone can still use, where a component
    /// that refused to render would take the whole host page down with it.
    /// </remarks>
    public static Texts For(string? language) => ReaderLanguage.IsEnglish(language) ? En : No;

    /// <summary>The language these words are in, as <see cref="ReaderLanguage.Of"/> spells it.</summary>
    public string Reader { get; private init; } = ReaderLanguage.Norwegian;
}
