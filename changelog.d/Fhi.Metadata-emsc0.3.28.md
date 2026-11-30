category: Fixed
- **The saved lists' state is now written on the circuit's dispatcher.** After an answer from Munin or from the browser,
  `VariableListState` went on writing its state and raising `Changed` on a thread-pool thread while a render could be
  reading the same state. It now continues on the context the call started on, which on Blazor Server is the circuit's
  dispatcher. Nothing had failed from it yet.
