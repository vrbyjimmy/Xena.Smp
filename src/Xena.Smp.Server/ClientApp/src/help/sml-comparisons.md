The comparison reads all participants that the SML has for this SMP and compares them with the service groups here. It runs in the background and changes nothing. Its report can be downloaded.

**What it finds**

- **Missing in the SML**: service groups that are not registered, so senders do not find them. They can be registered.
- **Only in the SML**: participants that lead to this SMP but have no service group. They can be removed from the SML, or created here as empty service groups, which is right after a loss of data.

**What a repair does**

- It works on the participants that you select, in the background, and leaves out those that are in order by then.
- A participant that is removed from the SML can be registered by another SMP. That can not be taken back for sure.
- The comparison itself stays as it was. Make a new one to see the state after a repair.

One comparison or repair runs at a time. `Smp:Sml:SyncRetentionDays` says how long comparisons are kept.
