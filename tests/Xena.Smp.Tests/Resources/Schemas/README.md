# Schemas of the tests

The tests validate the XML that Xena.Smp writes against the published schemas of the specifications. These are copies,
used by the tests only:

| Files | Source |
|---|---|
| `peppol-smp-types-v1-ext.xsd`, `peppol-identifiers-v1.xsd`, `peppol-directory-business-card-20180621.xsd` | [peppol-commons](https://github.com/phax/peppol-commons) (OpenPeppol) |
| `bdx-smp-201605.xsd` | OASIS BDXR SMP 1.0, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `bdxr2/**` | OASIS BDXR SMP 2.0, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `xmldsig-core-schema.xsd`, `xmldsig11-schema.xsd`, `ws-addr.xsd` | W3C, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `XAdES01903v132-201601.xsd`, `XAdES01903v141-201601.xsd` | ETSI, via [ph-xsds](https://github.com/phax/ph-xsds) |
| `CCTS_CCT_SchemaModule.xsd` | UN/CEFACT, via [ph-xsds](https://github.com/phax/ph-xsds) |

Each file keeps its own copyright notice.
