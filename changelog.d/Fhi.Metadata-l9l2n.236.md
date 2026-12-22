category: Fixed
- **The code picker no longer announces one tab's hit count while another tab is shown.** With a code list per tab, a
  search still waiting or out when the reader changed tab put its number in the shared status line, so a screen reader
  read it as the shown tab's. The status line now holds the shown tab's own count, also when the reader comes back to a
  tab. (Fhi.Metadata-l9l2n.236)
