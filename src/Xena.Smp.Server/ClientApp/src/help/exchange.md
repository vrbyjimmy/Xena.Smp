An export is an XML file with service groups, their endpoints and redirects, and their business cards when wanted. It can be imported into another Xena.Smp or phoss-SMP, and files of phoss-SMP can be imported here.

**Export**

- Your own service groups are downloaded at once. Larger exports run in the background; their files are in "Files of exports" for the days of `Smp:Jobs:ExportRetentionDays`.
- Users, settings, Access Points and the keys are not in the file. It is no backup of the database.

**Import**

- **Only check the file** shows everything that an import would do and changes nothing. Do that first.
- Service groups that exist here are left out unless existing ones are to be replaced. Then each is replaced as a whole with its endpoints and redirects; a business card that is not in the file stays.
- When anything in the file is wrong, nothing is imported.
- New service groups are registered in the SML when it is used. One that the SML refuses is not created, and the others go on.
- The import runs in the background. Its report stays in the jobs.
