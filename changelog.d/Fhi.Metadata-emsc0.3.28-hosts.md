category: Notes for hosts
- **Await `VariableListState`'s methods; never wait on them synchronously.** They now continue on the context they
  were called on, which on Blazor Server is the circuit's dispatcher. A host that blocks that dispatcher on one of them
  (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) now waits for good, where before the method finished on a pool
  thread.
