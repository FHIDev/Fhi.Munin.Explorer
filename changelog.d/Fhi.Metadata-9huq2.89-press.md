category: Fixed
- **In the list view, a press dragged off a control and released elsewhere no longer moves focus.** With or without
  `MuninExplorer:Features:ListPicker`, the list view reads where a press ended rather than where it began, so a press
  that starts on the control it guards, is dragged off and released somewhere else with no click, no longer counts as
  a press on that control. (Fhi.Metadata-9huq2.89)
