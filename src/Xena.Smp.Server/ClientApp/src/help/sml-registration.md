This SMP itself is registered in the SML once. Only then can its participants be registered, so that senders find it by the DNS.

**What happens**

- **Save** registers the SMP with its ID (`Smp:Sml:SmpId`) and its address, or changes the address when it is registered already.
- The SML ties the ID to the certificate of the keystore. All later calls need the same certificate; the page "SML certificate" announces a new one.
- Service groups that were created while the SML was not used are not registered by that. The SML comparison finds and registers them.

**Remove from the SML** is for the end of an SMP. The SML deletes all its participants too: nobody finds them any more, and another SMP can register them. The service groups here stay. Make an SML comparison before and keep its report: it lists the participants that were registered.
