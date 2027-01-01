-- A database of phoss-SMP 8.4.4-SNAPSHOT with Access Points (https://github.com/vrbyjimmy/phoss-smp, schema "public", UTC) with test data, made by its own administration and REST API (pg_dump of PostgreSQL 16).
CREATE TABLE public.flyway_schema_history (
    installed_rank integer NOT NULL,
    version character varying(50),
    description character varying(200) NOT NULL,
    type character varying(20) NOT NULL,
    script character varying(1000) NOT NULL,
    checksum integer,
    installed_by character varying(100) NOT NULL,
    installed_on timestamp without time zone DEFAULT now() NOT NULL,
    execution_time integer NOT NULL,
    success boolean NOT NULL
);

CREATE TABLE public.smp_access_point (
    id character varying(45) NOT NULL,
    name character varying(64) NOT NULL,
    endpointreference character varying(256) DEFAULT NULL::character varying,
    certificate text
);

CREATE TABLE public.smp_audit (
    id integer NOT NULL,
    dt timestamp without time zone NOT NULL,
    userid character varying(45) NOT NULL,
    actiontype character varying(10) NOT NULL,
    success boolean NOT NULL,
    action text
);

CREATE SEQUENCE public.smp_audit_id_seq
    AS integer
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1;

ALTER SEQUENCE public.smp_audit_id_seq OWNED BY public.smp_audit.id;

CREATE TABLE public.smp_bce (
    id character varying(45) NOT NULL,
    pid character varying(255) NOT NULL,
    name text,
    country character varying(3) NOT NULL,
    geoinfo text,
    identifiers text,
    websites text,
    contacts text,
    addon text,
    regdate date,
    names text
);

CREATE TABLE public.smp_endpoint (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    processidentifiertype character varying(25) NOT NULL,
    processidentifier character varying(200) NOT NULL,
    certificate text,
    endpointreference character varying(256),
    minimumauthenticationlevel character varying(256) DEFAULT NULL::character varying,
    requirebusinesslevelsignature boolean NOT NULL,
    serviceactivationdate timestamp without time zone,
    servicedescription text NOT NULL,
    serviceexpirationdate timestamp without time zone,
    technicalcontacturl character varying(256) NOT NULL,
    technicalinformationurl character varying(256) DEFAULT NULL::character varying,
    transportprofile character varying(256) NOT NULL,
    extension text,
    id character varying(45) DEFAULT ''::character varying NOT NULL,
    accesspointid character varying(45) DEFAULT NULL::character varying
);

CREATE TABLE public.smp_long_running_job (
    id character varying(45) NOT NULL,
    start_dt timestamp without time zone NOT NULL,
    job_data text NOT NULL,
    job_type character varying(100)
);

CREATE TABLE public.smp_ownership (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    username character varying(256) NOT NULL
);

CREATE TABLE public.smp_pmigration (
    id character varying(45) NOT NULL,
    direction character varying(45) NOT NULL,
    state character varying(45) NOT NULL,
    pid character varying(255) NOT NULL,
    initdt timestamp without time zone NOT NULL,
    migkey character varying(45) NOT NULL
);

CREATE TABLE public.smp_process (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    processidentifiertype character varying(25) NOT NULL,
    processidentifier character varying(200) NOT NULL,
    extension text
);

CREATE TABLE public.smp_secrole (
    id character varying(45) NOT NULL,
    creationdt timestamp without time zone,
    creationuserid character varying(45),
    lastmoddt timestamp without time zone,
    lastmoduserid character varying(45),
    deletedt timestamp without time zone,
    deleteuserid character varying(45),
    attrs text,
    name character varying(255) NOT NULL,
    description text
);

CREATE TABLE public.smp_sectotp (
    userid character varying(45) NOT NULL,
    secret character varying(128) NOT NULL,
    enabled boolean NOT NULL,
    regdt timestamp without time zone NOT NULL,
    lastslot bigint,
    reccodes character varying(4000)
);

COMMENT ON TABLE public.smp_sectotp IS 'SMP User TOTP enrollments';

COMMENT ON COLUMN public.smp_sectotp.userid IS 'The ID of the user this enrollment belongs to';

COMMENT ON COLUMN public.smp_sectotp.secret IS 'The Base32 encoded shared secret';

COMMENT ON COLUMN public.smp_sectotp.enabled IS 'Was the enrollment confirmed by the user?';

COMMENT ON COLUMN public.smp_sectotp.regdt IS 'The date and time the enrollment was created';

COMMENT ON COLUMN public.smp_sectotp.lastslot IS 'The last successfully used TOTP time slot';

COMMENT ON COLUMN public.smp_sectotp.reccodes IS 'The newline separated hashes of the unused recovery codes';

CREATE TABLE public.smp_secuser (
    id character varying(45) NOT NULL,
    creationdt timestamp without time zone,
    creationuserid character varying(45),
    lastmoddt timestamp without time zone,
    lastmoduserid character varying(45),
    deletedt timestamp without time zone,
    deleteuserid character varying(45),
    attrs text,
    loginname character varying(200) NOT NULL,
    email character varying(200),
    pwalgo character varying(100) NOT NULL,
    pwsalt text NOT NULL,
    pwhash text NOT NULL,
    firstname text,
    lastname text,
    description text,
    locale character varying(20),
    lastlogindt timestamp without time zone,
    logincount integer,
    failedlogins integer,
    disabled boolean NOT NULL
);

CREATE TABLE public.smp_secusergroup (
    id character varying(45) NOT NULL,
    creationdt timestamp without time zone,
    creationuserid character varying(45),
    lastmoddt timestamp without time zone,
    lastmoduserid character varying(45),
    deletedt timestamp without time zone,
    deleteuserid character varying(45),
    attrs text,
    name character varying(255) NOT NULL,
    description text,
    userids text,
    roleids text
);

CREATE TABLE public.smp_secusertoken (
    id character varying(45) NOT NULL,
    creationdt timestamp without time zone,
    creationuserid character varying(45),
    lastmoddt timestamp without time zone,
    lastmoduserid character varying(45),
    deletedt timestamp without time zone,
    deleteuserid character varying(45),
    attrs text,
    accesstokens text,
    userid character varying(45) NOT NULL,
    description text
);

CREATE TABLE public.smp_service_group (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    extension text,
    customproperties text
);

CREATE TABLE public.smp_service_metadata (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    extension text
);

CREATE TABLE public.smp_service_metadata_red (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    certificateuid character varying(256) DEFAULT NULL::character varying,
    redirectionurl text NOT NULL,
    extension text,
    certificate text
);

CREATE TABLE public.smp_settings (
    id character varying(45) NOT NULL,
    value character varying(500)
);

COMMENT ON COLUMN public.smp_settings.id IS 'Internal ID';

COMMENT ON COLUMN public.smp_settings.value IS 'The action and arguments that were performed';

CREATE TABLE public.smp_sml_info (
    id character varying(45) NOT NULL,
    displayname character varying(256) NOT NULL,
    dnszone character varying(256) NOT NULL,
    serviceurl character varying(500) NOT NULL,
    managesmp character varying(256) NOT NULL,
    manageparticipant character varying(256) NOT NULL,
    clientcert boolean NOT NULL
);

CREATE TABLE public.smp_sys_message (
    messagetype character varying(1) NOT NULL,
    lastupdate timestamp without time zone,
    message text
);

CREATE TABLE public.smp_sys_migration (
    migration_id character varying(256) NOT NULL,
    execution_dt timestamp without time zone NOT NULL,
    success boolean NOT NULL,
    error_msg text
);

CREATE TABLE public.smp_tprofile (
    id character varying(45) NOT NULL,
    name text NOT NULL,
    deprecated boolean NOT NULL
);

CREATE TABLE public.tomcat_sessions (
    session_id character varying(100) NOT NULL,
    valid_session character(1) DEFAULT '1'::bpchar NOT NULL,
    max_inactive integer NOT NULL,
    last_access bigint NOT NULL,
    app_name character varying(255),
    session_data bytea
);

COMMENT ON TABLE public.tomcat_sessions IS 'Tomcat Persistent Session Storage';

ALTER TABLE ONLY public.smp_audit ALTER COLUMN id SET DEFAULT nextval('public.smp_audit_id_seq'::regclass);

INSERT INTO public.flyway_schema_history VALUES (1, '1', 'InitDatabase-5.2-PostgreSQL', 'SQL', 'V1__InitDatabase-5.2-PostgreSQL.sql', 1019240535, 'postgres', '2027-01-01 02:15:34.515489', 65, true);
INSERT INTO public.flyway_schema_history VALUES (2, '2', 'MigrateDBUsersToPhotonUsers', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V2__MigrateDBUsersToPhotonUsers', NULL, 'postgres', '2027-01-01 02:15:34.690941', 6, true);
INSERT INTO public.flyway_schema_history VALUES (3, '3', 'ParticipantMigration-PostgreSQL', 'SQL', 'V3__ParticipantMigration-PostgreSQL.sql', -1346629445, 'postgres', '2027-01-01 02:15:34.728503', 7, true);
INSERT INTO public.flyway_schema_history VALUES (4, '4', 'TransportProfile-PostgreSQL', 'SQL', 'V4__TransportProfile-PostgreSQL.sql', 1726058668, 'postgres', '2027-01-01 02:15:34.745605', 8, true);
INSERT INTO public.flyway_schema_history VALUES (5, '5', 'MigrateTransportProfilesToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V5__MigrateTransportProfilesToDB', NULL, 'postgres', '2027-01-01 02:15:34.76347', 23, true);
INSERT INTO public.flyway_schema_history VALUES (6, '6', 'Audit-PostgreSQL', 'SQL', 'V6__Audit-PostgreSQL.sql', -1348807025, 'postgres', '2027-01-01 02:15:34.802176', 10, true);
INSERT INTO public.flyway_schema_history VALUES (7, '7', 'Role-PostgreSQL', 'SQL', 'V7__Role-PostgreSQL.sql', -1831128373, 'postgres', '2027-01-01 02:15:34.824275', 9, true);
INSERT INTO public.flyway_schema_history VALUES (8, '8', 'User-PostgreSQL', 'SQL', 'V8__User-PostgreSQL.sql', 764007156, 'postgres', '2027-01-01 02:15:34.853374', 8, true);
INSERT INTO public.flyway_schema_history VALUES (9, '9', 'UserGroup-PostgreSQL', 'SQL', 'V9__UserGroup-PostgreSQL.sql', 1630733546, 'postgres', '2027-01-01 02:15:34.868093', 9, true);
INSERT INTO public.flyway_schema_history VALUES (10, '10', 'MigrateRolesToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V10__MigrateRolesToDB', NULL, 'postgres', '2027-01-01 02:15:34.887212', 2, true);
INSERT INTO public.flyway_schema_history VALUES (11, '11', 'MigrateUsersToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V11__MigrateUsersToDB', NULL, 'postgres', '2027-01-01 02:15:34.892956', 2, true);
INSERT INTO public.flyway_schema_history VALUES (12, '12', 'MigrateUserGroupsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V12__MigrateUserGroupsToDB', NULL, 'postgres', '2027-01-01 02:15:34.898106', 1, true);
INSERT INTO public.flyway_schema_history VALUES (13, '13', 'Settings-PostgreSQL', 'SQL', 'V13__Settings-PostgreSQL.sql', -1264263382, 'postgres', '2027-01-01 02:15:34.902546', 15, true);
INSERT INTO public.flyway_schema_history VALUES (14, '14', 'MigrateSettingsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V14__MigrateSettingsToDB', NULL, 'postgres', '2027-01-01 02:15:34.928311', 9, true);
INSERT INTO public.flyway_schema_history VALUES (15, '15', 'MigrateDBUsersToPhotonUsers', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V15__MigrateDBUsersToPhotonUsers', NULL, 'postgres', '2027-01-01 02:15:34.947578', 210, true);
INSERT INTO public.flyway_schema_history VALUES (16, '16', 'RedirectionRename-PostgreSQL', 'SQL', 'V16__RedirectionRename-PostgreSQL.sql', 1908044272, 'postgres', '2027-01-01 02:15:35.161956', 2, true);
INSERT INTO public.flyway_schema_history VALUES (17, '17', 'SecUserTypeChange-PostgreSQL', 'SQL', 'V17__SecUserTypeChange-PostgreSQL.sql', -244575811, 'postgres', '2027-01-01 02:15:35.179251', 22, true);
INSERT INTO public.flyway_schema_history VALUES (18, '18', 'BCEAddNames-PostgreSQL', 'SQL', 'V18__BCEAddNames-PostgreSQL.sql', 1779173188, 'postgres', '2027-01-01 02:15:35.208962', 5, true);
INSERT INTO public.flyway_schema_history VALUES (19, '19', 'RedirectionUrlLength-PostgreSQL', 'SQL', 'V19__RedirectionUrlLength-PostgreSQL.sql', -155351044, 'postgres', '2027-01-01 02:15:35.221985', 3, true);
INSERT INTO public.flyway_schema_history VALUES (20, '20', 'UserToken-PostgreSQL', 'SQL', 'V20__UserToken-PostgreSQL.sql', 1425535207, 'postgres', '2027-01-01 02:15:35.229977', 3, true);
INSERT INTO public.flyway_schema_history VALUES (21, '21', 'MigrateUserTokensToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V21__MigrateUserTokensToDB', NULL, 'postgres', '2027-01-01 02:15:35.238327', 3, true);
INSERT INTO public.flyway_schema_history VALUES (22, '22', 'ServiceGroupMaxLenChange-PostgreSQL', 'SQL', 'V22__ServiceGroupMaxLenChange-PostgreSQL.sql', -260629040, 'postgres', '2027-01-01 02:15:35.260261', 15, true);
INSERT INTO public.flyway_schema_history VALUES (23, '23', 'TomcatSession-PostgreSQL', 'SQL', 'V23__TomcatSession-PostgreSQL.sql', -457374953, 'postgres', '2027-01-01 02:15:35.280444', 8, true);
INSERT INTO public.flyway_schema_history VALUES (24, '24', 'SMLInfo-PostgreSQL', 'SQL', 'V24__SMLInfo-PostgreSQL.sql', 1251669873, 'postgres', '2027-01-01 02:15:35.301489', 5, true);
INSERT INTO public.flyway_schema_history VALUES (25, '25', 'MigrateSMLInfoToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V25__MigrateSMLInfoToDB', NULL, 'postgres', '2027-01-01 02:15:35.3148', 7, true);
INSERT INTO public.flyway_schema_history VALUES (26, '26', 'SysMigration-PostgreSQL', 'SQL', 'V26__SysMigration-PostgreSQL.sql', 359803905, 'postgres', '2027-01-01 02:15:35.328563', 6, true);
INSERT INTO public.flyway_schema_history VALUES (27, '27', 'MigrateSystemMigrationsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V27__MigrateSystemMigrationsToDB', NULL, 'postgres', '2027-01-01 02:15:35.34298', 2, true);
INSERT INTO public.flyway_schema_history VALUES (28, '28', 'SysMessage-PostgreSQL', 'SQL', 'V28__SysMessage-PostgreSQL.sql', 660914440, 'postgres', '2027-01-01 02:15:35.34882', 2, true);
INSERT INTO public.flyway_schema_history VALUES (29, '29', 'MigrateSystemMessageToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V29__MigrateSystemMessageToDB', NULL, 'postgres', '2027-01-01 02:15:35.357239', 3, true);
INSERT INTO public.flyway_schema_history VALUES (30, '30', 'LongRunningJob-PostgreSQL', 'SQL', 'V30__LongRunningJob-PostgreSQL.sql', 150825162, 'postgres', '2027-01-01 02:15:35.364222', 3, true);
INSERT INTO public.flyway_schema_history VALUES (31, '31', 'MigrateLongRunningJobsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V31__MigrateLongRunningJobsToDB', NULL, 'postgres', '2027-01-01 02:15:35.371811', 1, true);
INSERT INTO public.flyway_schema_history VALUES (32, '32', 'ServiceGroupCustomProperties-PostgreSQL', 'SQL', 'V32__ServiceGroupCustomProperties-PostgreSQL.sql', 1511051950, 'postgres', '2027-01-01 02:15:35.374827', 1, true);
INSERT INTO public.flyway_schema_history VALUES (33, '33', 'EndpointID-PostgreSQL', 'SQL', 'V33__EndpointID-PostgreSQL.sql', 1116239569, 'postgres', '2027-01-01 02:15:35.380269', 6, true);
INSERT INTO public.flyway_schema_history VALUES (34, '34', 'LongRunningJobColumnLength-PostgreSQL', 'SQL', 'V34__LongRunningJobColumnLength-PostgreSQL.sql', 80611458, 'postgres', '2027-01-01 02:15:35.393984', 2, true);
INSERT INTO public.flyway_schema_history VALUES (35, '35', 'LongRunningJobType-PostgreSQL', 'SQL', 'V35__LongRunningJobType-PostgreSQL.sql', -383700063, 'postgres', '2027-01-01 02:15:35.402175', 8, true);
INSERT INTO public.flyway_schema_history VALUES (36, '36', 'UserIDMaxLenChange-PostgreSQL', 'SQL', 'V36__UserIDMaxLenChange-PostgreSQL.sql', 1717067903, 'postgres', '2027-01-01 02:15:35.418081', 25, true);
INSERT INTO public.flyway_schema_history VALUES (37, '37', 'UserTotp-PostgreSQL', 'SQL', 'V37__UserTotp-PostgreSQL.sql', 1178853892, 'postgres', '2027-01-01 02:15:35.4496', 9, true);
INSERT INTO public.flyway_schema_history VALUES (38, '38', 'MissingIndexes-PostgreSQL', 'SQL', 'V38__MissingIndexes-PostgreSQL.sql', -1539841905, 'postgres', '2027-01-01 02:15:35.468426', 15, true);
INSERT INTO public.flyway_schema_history VALUES (39, '39', 'AccessPoint-PostgreSQL', 'SQL', 'V39__AccessPoint-PostgreSQL.sql', -306082245, 'postgres', '2027-01-01 02:15:35.491769', 16, true);

INSERT INTO public.smp_access_point VALUES ('1dc14812-ed8c-448d-b3a3-3ba9cdcbdea1', 'main', 'https://ap.example.org/main', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit');

INSERT INTO public.smp_audit VALUES (1, '2027-01-01 02:15:35.633585', '$GUEST$', 'create', true, '{"systemmigrationresult":["ensure-transport-profiles-128",true,null]}');
INSERT INTO public.smp_audit VALUES (2, '2027-01-01 02:15:35.636451', '$GUEST$', 'execute', true, '{"sql-migration-success":["7","Role-PostgreSQL","V7__Role-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V7__Role-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (3, '2027-01-01 02:15:35.636487', '$GUEST$', 'execute', true, '{"sql-migration-success":["8","User-PostgreSQL","V8__User-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V8__User-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (4, '2027-01-01 02:15:35.637668', '$GUEST$', 'execute', true, '{"sql-migration-success":["9","UserGroup-PostgreSQL","V9__UserGroup-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V9__UserGroup-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (5, '2027-01-01 02:15:35.642869', '$GUEST$', 'execute', true, '{"sql-migration-success":["11","MigrateUsersToDB","com.helger.phoss.smp.backend.sql.migration.V11__MigrateUsersToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (6, '2027-01-01 02:15:35.643245', '$GUEST$', 'execute', true, '{"sql-migration-success":["12","MigrateUserGroupsToDB","com.helger.phoss.smp.backend.sql.migration.V12__MigrateUserGroupsToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (7, '2027-01-01 02:15:35.645224', '$GUEST$', 'execute', true, '{"sql-migration-success":["13","Settings-PostgreSQL","V13__Settings-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V13__Settings-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (8, '2027-01-01 02:15:35.642529', '$GUEST$', 'execute', true, '{"sql-migration-success":["10","MigrateRolesToDB","com.helger.phoss.smp.backend.sql.migration.V10__MigrateRolesToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (9, '2027-01-01 02:15:35.646912', '$GUEST$', 'execute', true, '{"sql-migration-success":["14","MigrateSettingsToDB","com.helger.phoss.smp.backend.sql.migration.V14__MigrateSettingsToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (10, '2027-01-01 02:15:35.648327', '$GUEST$', 'execute', true, '{"sql-migration-success":["15","MigrateDBUsersToPhotonUsers","com.helger.phoss.smp.backend.sql.migration.V15__MigrateDBUsersToPhotonUsers","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (11, '2027-01-01 02:15:35.64881', '$GUEST$', 'execute', true, '{"sql-migration-success":["16","RedirectionRename-PostgreSQL","V16__RedirectionRename-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V16__RedirectionRename-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (12, '2027-01-01 02:15:35.64934', '$GUEST$', 'execute', true, '{"sql-migration-success":["17","SecUserTypeChange-PostgreSQL","V17__SecUserTypeChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V17__SecUserTypeChange-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (13, '2027-01-01 02:15:35.652102', '$GUEST$', 'execute', true, '{"sql-migration-success":["18","BCEAddNames-PostgreSQL","V18__BCEAddNames-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V18__BCEAddNames-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (14, '2027-01-01 02:15:35.652418', '$GUEST$', 'execute', true, '{"sql-migration-success":["19","RedirectionUrlLength-PostgreSQL","V19__RedirectionUrlLength-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V19__RedirectionUrlLength-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (15, '2027-01-01 02:15:35.653117', '$GUEST$', 'execute', true, '{"sql-migration-success":["20","UserToken-PostgreSQL","V20__UserToken-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V20__UserToken-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (16, '2027-01-01 02:15:35.653899', '$GUEST$', 'execute', true, '{"sql-migration-success":["21","MigrateUserTokensToDB","com.helger.phoss.smp.backend.sql.migration.V21__MigrateUserTokensToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (17, '2027-01-01 02:15:35.654566', '$GUEST$', 'execute', true, '{"sql-migration-success":["22","ServiceGroupMaxLenChange-PostgreSQL","V22__ServiceGroupMaxLenChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V22__ServiceGroupMaxLenChange-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (18, '2027-01-01 02:15:35.656112', '$GUEST$', 'execute', true, '{"sql-migration-success":["23","TomcatSession-PostgreSQL","V23__TomcatSession-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V23__TomcatSession-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (19, '2027-01-01 02:15:35.656996', '$GUEST$', 'execute', true, '{"sql-migration-success":["24","SMLInfo-PostgreSQL","V24__SMLInfo-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V24__SMLInfo-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (20, '2027-01-01 02:15:35.657857', '$GUEST$', 'execute', true, '{"sql-migration-success":["26","SysMigration-PostgreSQL","V26__SysMigration-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V26__SysMigration-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (21, '2027-01-01 02:15:35.657819', '$GUEST$', 'execute', true, '{"sql-migration-success":["25","MigrateSMLInfoToDB","com.helger.phoss.smp.backend.sql.migration.V25__MigrateSMLInfoToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (22, '2027-01-01 02:15:35.658609', '$GUEST$', 'execute', true, '{"sql-migration-success":["27","MigrateSystemMigrationsToDB","com.helger.phoss.smp.backend.sql.migration.V27__MigrateSystemMigrationsToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (23, '2027-01-01 02:15:35.659283', '$GUEST$', 'execute', true, '{"sql-migration-success":["28","SysMessage-PostgreSQL","V28__SysMessage-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V28__SysMessage-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (24, '2027-01-01 02:15:35.659404', '$GUEST$', 'execute', true, '{"sql-migration-success":["30","LongRunningJob-PostgreSQL","V30__LongRunningJob-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V30__LongRunningJob-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (25, '2027-01-01 02:15:35.659351', '$GUEST$', 'execute', true, '{"sql-migration-success":["29","MigrateSystemMessageToDB","com.helger.phoss.smp.backend.sql.migration.V29__MigrateSystemMessageToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (84, '2027-01-01 02:18:21.387307', 'admin', 'delete', true, '{"user":["id25"]}');
INSERT INTO public.smp_audit VALUES (26, '2027-01-01 02:15:35.660251', '$GUEST$', 'execute', true, '{"sql-migration-success":["31","MigrateLongRunningJobsToDB","com.helger.phoss.smp.backend.sql.migration.V31__MigrateLongRunningJobsToDB","JDBC","/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar"]}');
INSERT INTO public.smp_audit VALUES (31, '2027-01-01 02:15:35.661364', '$GUEST$', 'execute', true, '{"sql-migration-success":["35","LongRunningJobType-PostgreSQL","V35__LongRunningJobType-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V35__LongRunningJobType-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (33, '2027-01-01 02:15:35.667528', '$GUEST$', 'execute', true, '{"sql-migration-success":["38","MissingIndexes-PostgreSQL","V38__MissingIndexes-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V38__MissingIndexes-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (27, '2027-01-01 02:15:35.660364', '$GUEST$', 'execute', true, '{"sql-migration-success":["32","ServiceGroupCustomProperties-PostgreSQL","V32__ServiceGroupCustomProperties-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V32__ServiceGroupCustomProperties-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (30, '2027-01-01 02:15:35.661345', '$GUEST$', 'execute', true, '{"sql-migration-success":["34","LongRunningJobColumnLength-PostgreSQL","V34__LongRunningJobColumnLength-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V34__LongRunningJobColumnLength-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (32, '2027-01-01 02:15:35.66716', '$GUEST$', 'execute', true, '{"sql-migration-success":["37","UserTotp-PostgreSQL","V37__UserTotp-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V37__UserTotp-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (28, '2027-01-01 02:15:35.661189', '$GUEST$', 'execute', true, '{"sql-migration-success":["33","EndpointID-PostgreSQL","V33__EndpointID-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V33__EndpointID-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (29, '2027-01-01 02:15:35.664052', '$GUEST$', 'execute', true, '{"sql-migration-success":["36","UserIDMaxLenChange-PostgreSQL","V36__UserIDMaxLenChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V36__UserIDMaxLenChange-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (34, '2027-01-01 02:15:35.667903', '$GUEST$', 'execute', true, '{"sql-migration-success":["39","AccessPoint-PostgreSQL","V39__AccessPoint-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/fork-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.4.4-SNAPSHOT.jar!/db/migrate-postgresql/V39__AccessPoint-PostgreSQL.sql"]}');
INSERT INTO public.smp_audit VALUES (35, '2027-01-01 02:15:35.994478', '$GUEST$', 'create', true, '{"user":["admin","admin@helger.com","admin@helger.com",null,"Administrator",null,"en_US",{},false,"predefined"]}');
INSERT INTO public.smp_audit VALUES (36, '2027-01-01 02:15:36.001688', '$GUEST$', 'create', true, '{"role":["config","Config user",null,"predefined"]}');
INSERT INTO public.smp_audit VALUES (37, '2027-01-01 02:15:36.009236', '$GUEST$', 'create', true, '{"role":["writablerestapi","Writable REST API access",null,"predefined"]}');
INSERT INTO public.smp_audit VALUES (38, '2027-01-01 02:15:36.013162', '$GUEST$', 'create', true, '{"usergroup":["ugadmin","Administrators",null,{},"predefined"]}');
INSERT INTO public.smp_audit VALUES (39, '2027-01-01 02:15:36.024143', '$GUEST$', 'modify', true, '{"usergroup":["assign-user","ugadmin","admin"]}');
INSERT INTO public.smp_audit VALUES (40, '2027-01-01 02:15:36.028735', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugadmin","config"]}');
INSERT INTO public.smp_audit VALUES (41, '2027-01-01 02:15:36.036283', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugadmin","writablerestapi"]}');
INSERT INTO public.smp_audit VALUES (42, '2027-01-01 02:15:36.047096', '$GUEST$', 'create', true, '{"usergroup":["ugconfig","Config user",null,{},"predefined"]}');
INSERT INTO public.smp_audit VALUES (43, '2027-01-01 02:15:36.049175', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugconfig","config"]}');
INSERT INTO public.smp_audit VALUES (44, '2027-01-01 02:15:36.062121', '$GUEST$', 'create', true, '{"usergroup":["ugwritablerestapi","Writable REST API users",null,{},"predefined"]}');
INSERT INTO public.smp_audit VALUES (45, '2027-01-01 02:15:36.064111', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi"]}');
INSERT INTO public.smp_audit VALUES (46, '2027-01-01 02:16:11.646346', 'admin', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-a","admin","<Group xmlns=\"urn:example:ext\"><Value a=\"1\">Group ž</Value></Group>",true]}');
INSERT INTO public.smp_audit VALUES (47, '2027-01-01 02:16:11.7018', 'admin', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-b","admin",null,true]}');
INSERT INTO public.smp_audit VALUES (48, '2027-01-01 02:16:11.754974', 'admin', 'create', true, '{"smpaccesspoint":["1dc14812-ed8c-448d-b3a3-3ba9cdcbdea1","main","https://ap.example.org/main"]}');
INSERT INTO public.smp_audit VALUES (49, '2027-01-01 02:16:11.898374', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-a-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-a","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1",["[[SMPProcess@0x08178eac: Extensions=[SMPExtensionList@0x1681ab13: Extensions=[[SMPExtension@0x078e7bb2: Any=[Process: null]]]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x35da94d9: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:2017:poacc:billing:01:1.0]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x010c0e20: Extensions=[SMPExtensionList@0x1a4ee421: Extensions=[[SMPExtension@0x6e694f31: Any=[End: null]]]]]; ID=id0; TransportProfile=peppol-transport-as4-v2_0; AccessPoint=null; EndpointReference=https://ap.example.org/as4; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=true; MinimumAuthenticationLevel=2; ServiceActivationDate=2026-01-15T08:30; ServiceExpirationDate=2029-07-31T22:00Z; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=https://example.org/info]], bdxr-transport-ebms3-as4-v1p0=[[[SMPEndpoint@0x0f747279: Extensions=[SMPExtensionList@0x6e6810b9: Extensions=[]]]; ID=id1; TransportProfile=bdxr-transport-ebms3-as4-v1p0; AccessPoint=null; EndpointReference=https://ap.example.org/cef; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]","[[SMPProcess@0x03ea8eb9: Extensions=[SMPExtensionList@0x275e5932: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x0b95101a: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x25d63409: Extensions=[SMPExtensionList@0x721ee94c: Extensions=[]]]; ID=id2; TransportProfile=peppol-transport-as4-v2_0; AccessPoint=null; EndpointReference=https://ap.example.org/second; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],"[{\"Any\":\"<Info xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Info ž</Value></Info>\"}]"]}');
INSERT INTO public.smp_audit VALUES (50, '2027-01-01 02:16:11.957258', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-b-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-b","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1",["[[SMPProcess@0x7f52798c: Extensions=[SMPExtensionList@0x67e60415: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x77e4cb5e: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:2017:poacc:billing:01:1.0]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x2091dbe5: Extensions=[SMPExtensionList@0x4c635862: Extensions=[]]]; ID=id3; TransportProfile=peppol-transport-as4-v2_0; AccessPoint=null; EndpointReference=https://ap.example.org/main; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=2026-10-25T00:30Z; ServiceExpirationDate=null; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO public.smp_audit VALUES (51, '2027-01-01 02:16:12.062381', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-b-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1","iso6523-actorid-upis::9915:takeover-b","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1",["[[SMPProcess@0x70e35fad: Extensions=[SMPExtensionList@0x45351ad6: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x414dde86: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x0dacb89c: Extensions=[SMPExtensionList@0x67d880b3: Extensions=[]]]; ID=id4; TransportProfile=peppol-transport-as4-v2_0; AccessPoint=null; EndpointReference=https://ap.example.org/orders; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO public.smp_audit VALUES (52, '2027-01-01 02:16:12.118531', 'admin', 'create', true, '{"smpredirect":["iso6523-actorid-upis::9915:takeover-a-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-a","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","https://smp2.example.org/iso6523-actorid-upis%3A%3A9915%3Atakeover-a/services/busdox-docid-qns%3A%3Aurn%3Aoasis%3Anames%3Aspecification%3Aubl%3Aschema%3Axsd%3ACreditNote-2%3A%3ACreditNote%23%23urn%3Acen.eu%3Aen16931%3A2017%23compliant%23urn%3Afdc%3Apeppol.eu%3A2017%3Apoacc%3Abilling%3A3.0%3A%3A2.1","CN=PSM000002,O=Other,C=CZ",null,null]}');
INSERT INTO public.smp_audit VALUES (53, '2027-01-01 02:16:12.211729', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO public.smp_audit VALUES (54, '2027-01-01 02:16:20.902118', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO public.smp_audit VALUES (55, '2027-01-01 02:16:38.545673', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO public.smp_audit VALUES (56, '2027-01-01 02:17:36.397991', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO public.smp_audit VALUES (57, '2027-01-01 02:17:37.799131', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (58, '2027-01-01 02:17:37.801364', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (59, '2027-01-01 02:17:37.803978', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (60, '2027-01-01 02:17:37.806743', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (61, '2027-01-01 02:17:39.060783', 'admin', 'create', true, '{"smpbusinesscard":["iso6523-actorid-upis::9915:takeover-a",1]}');
INSERT INTO public.smp_audit VALUES (62, '2027-01-01 02:17:39.272242', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO public.smp_audit VALUES (63, '2027-01-01 02:17:39.693583', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO public.smp_audit VALUES (64, '2027-01-01 02:17:39.697511', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO public.smp_audit VALUES (65, '2027-01-01 02:17:40.995538', 'admin', 'create', true, '{"user":["id23","jana@example.org","jana@example.org","Jana","Nováková","","en_US",{},false,"custom"]}');
INSERT INTO public.smp_audit VALUES (66, '2027-01-01 02:17:40.999149', 'admin', 'modify', true, '{"usergroup":["assign-user","ugadmin","id23"]}');
INSERT INTO public.smp_audit VALUES (67, '2027-01-01 02:17:42.308472', 'admin', 'create', true, '{"user":["id24","petr@example.org","petr@example.org","Petr","Svoboda","","en_US",{},false,"custom"]}');
INSERT INTO public.smp_audit VALUES (68, '2027-01-01 02:17:42.310763', 'admin', 'modify', true, '{"usergroup":["assign-user","ugwritablerestapi","id24"]}');
INSERT INTO public.smp_audit VALUES (69, '2027-01-01 02:17:43.639999', 'admin', 'create', true, '{"user":["id25","old@example.org","old@example.org","Old","User","","en_US",{},false,"custom"]}');
INSERT INTO public.smp_audit VALUES (70, '2027-01-01 02:17:43.641864', 'admin', 'modify', true, '{"usergroup":["assign-user","ugconfig","id25"]}');
INSERT INTO public.smp_audit VALUES (71, '2027-01-01 02:17:44.928246', 'admin', 'create', true, '{"usertoken":["id26",{},"id24",null]}');
INSERT INTO public.smp_audit VALUES (72, '2027-01-01 02:17:51.140682', 'id23', 'execute', true, '{"login-user":["id23","jana@example.org"]}');
INSERT INTO public.smp_audit VALUES (73, '2027-01-01 02:17:51.142972', 'id23', 'modify', true, '{"user":["update-last-login","id23"]}');
INSERT INTO public.smp_audit VALUES (74, '2027-01-01 02:17:52.382936', 'id23', 'create', true, '{"SmpUserTotp":["id23"]}');
INSERT INTO public.smp_audit VALUES (75, '2027-01-01 02:17:53.757454', 'id23', 'modify', true, '{"SmpUserTotp":["set-last-used-time-slot","id23",59958995]}');
INSERT INTO public.smp_audit VALUES (76, '2027-01-01 02:17:53.760059', 'id23', 'modify', true, '{"SmpUserTotp":["set-enabled","id23",true]}');
INSERT INTO public.smp_audit VALUES (77, '2027-01-01 02:17:53.763174', 'id23', 'modify', true, '{"SmpUserTotp":["set-recovery-codes","id23",10]}');
INSERT INTO public.smp_audit VALUES (78, '2027-01-01 02:18:10.433053', 'id24', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-c","id24",null,true]}');
INSERT INTO public.smp_audit VALUES (79, '2027-01-01 02:18:10.466718', 'id24', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-c-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1","iso6523-actorid-upis::9915:takeover-c","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1",["[[SMPProcess@0x175f6b66: Extensions=[SMPExtensionList@0x6f54a411: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x5f985243: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x625b8a16: Extensions=[SMPExtensionList@0x0eb3d960: Extensions=[]]]; ID=id27; TransportProfile=peppol-transport-as4-v2_0; AccessPoint=null; EndpointReference=https://ap.example.org/c; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO public.smp_audit VALUES (80, '2027-01-01 02:18:20.126797', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO public.smp_audit VALUES (81, '2027-01-01 02:18:20.128243', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO public.smp_audit VALUES (82, '2027-01-01 02:18:20.132358', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO public.smp_audit VALUES (83, '2027-01-01 02:18:20.136351', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO public.smp_audit VALUES (85, '2027-01-01 02:18:21.388262', 'admin', 'execute', true, '{"logout":["id25","user-not-logged-in"]}');
INSERT INTO public.smp_audit VALUES (86, '2027-01-01 02:18:54.429271', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO public.smp_audit VALUES (87, '2027-01-01 02:18:54.430399', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO public.smp_audit VALUES (88, '2027-01-01 02:18:54.431516', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO public.smp_audit VALUES (89, '2027-01-01 02:18:54.433167', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO public.smp_audit VALUES (90, '2027-01-01 02:19:07.207711', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO public.smp_audit VALUES (91, '2027-01-01 02:19:07.211124', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO public.smp_audit VALUES (92, '2027-01-01 02:19:07.212579', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO public.smp_audit VALUES (93, '2027-01-01 02:19:07.214386', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO public.smp_audit VALUES (94, '2027-01-01 02:19:09.685618', 'admin', 'execute', true, '{"update-system-message":["ERROR","Údržba v sobotu"]}');
INSERT INTO public.smp_audit VALUES (95, '2027-01-01 02:19:23.130263', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO public.smp_audit VALUES (96, '2027-01-01 02:19:23.131204', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO public.smp_audit VALUES (97, '2027-01-01 02:19:23.132233', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO public.smp_audit VALUES (98, '2027-01-01 02:19:23.133544', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO public.smp_audit VALUES (99, '2027-01-01 02:19:26.305932', '$GUEST$', 'execute', true, '{"logout":["id23"]}');
INSERT INTO public.smp_audit VALUES (100, '2027-01-01 02:19:26.30832', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO public.smp_audit VALUES (101, '2027-01-01 02:19:33.861581', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO public.smp_audit VALUES (102, '2027-01-01 02:19:35.36171', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (103, '2027-01-01 02:19:35.365169', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (104, '2027-01-01 02:19:35.367946', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (105, '2027-01-01 02:19:35.371831', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (106, '2027-01-01 02:19:45.129418', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO public.smp_audit VALUES (107, '2027-01-01 02:19:46.242919', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (108, '2027-01-01 02:19:46.245828', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (109, '2027-01-01 02:19:46.248943', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (110, '2027-01-01 02:19:46.252363', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (111, '2027-01-01 02:19:54.90136', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO public.smp_audit VALUES (112, '2027-01-01 02:19:56.350882', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (113, '2027-01-01 02:19:56.355069', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (114, '2027-01-01 02:19:56.357517', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO public.smp_audit VALUES (115, '2027-01-01 02:19:56.361886', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');

INSERT INTO public.smp_bce VALUES ('id20', 'iso6523-actorid-upis::9915:takeover-a', NULL, 'CZ', 'Jihlava', '[{"id":"id21","scheme":"VAT","value":"CZ12345678"}]', '["https://example.org"]', '[{"id":"id22","type":"support","name":"Jana","phone":"+420 1","email":"jana@example.org"}]', 'Poznámka', '2024-02-29', '[{"name":"Převzatá firma s.r.o.","language":"cs"},{"name":"Taken over Ltd.","language":"en"}]');

INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/as4', '2', true, '2026-01-15 08:30:00', 'Účetní služba & příjem', '2029-07-31 22:00:00', 'https://example.org/contact', 'https://example.org/info', 'peppol-transport-as4-v2_0', '[{"Any":"<End xmlns=\"urn:example:ext\"><Value a=\"1\">End ž</Value></End>"}]', 'id0', NULL);
INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/cef', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'bdxr-transport-ebms3-as4-v1p0', NULL, 'id1', NULL);
INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/second', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id2', NULL);
INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', NULL, NULL, NULL, false, '2026-10-25 00:30:00', 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id3', '1dc14812-ed8c-448d-b3a3-3ba9cdcbdea1');
INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/orders', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id4', NULL);
INSERT INTO public.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/c', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id27', NULL);

INSERT INTO public.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'admin');
INSERT INTO public.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'admin');
INSERT INTO public.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'id24');

INSERT INTO public.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', '[{"Any":"<Process xmlns=\"urn:example:ext\"><Value a=\"1\">Process ž</Value></Process>"}]');
INSERT INTO public.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);
INSERT INTO public.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', NULL);
INSERT INTO public.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);
INSERT INTO public.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);

INSERT INTO public.smp_secrole VALUES ('config', '2027-01-01 02:15:35.997936', NULL, NULL, NULL, NULL, NULL, NULL, 'Config user', NULL);
INSERT INTO public.smp_secrole VALUES ('writablerestapi', '2027-01-01 02:15:36.008146', NULL, NULL, NULL, NULL, NULL, NULL, 'Writable REST API access', NULL);

INSERT INTO public.smp_sectotp VALUES ('id23', 'Q227WQDRVGQTSNKX44664KI2QMZMAFO6', true, '2027-01-01 02:17:52.380601', 59958995, 'c80e0df163b11466df0c99cb35822adfc89aa51f4c498bae623e3a0583d7e5bb7c0f7d46af41da6f6536c23f8eaeecfead0e6924c7f1e23e9a882b661147337e
e12bf83f10637056bd8b2e732213703a35e9b7d3ccd98bc0ca01ca6621391a1f8595856f49ce40cc915719983542b5e38c7beb5883c3fe1e5e8027af86971f73
5546e4480bde74c6c1d876b0df9bd7bbadbde246d7983f387edf568f10bf267dcaf42e8a3a57760fa621282de5f15b6fa03c119dabf60345922066c5ddf575b3
e433663d0270fdf2e67bc938041e0b18f5e3287cd8a7d973e1bb527535550d41a12253742f172ee9188a7009981e8257ad356597c40fc79d663ef81e614743f0
ec2e1d0e0d9aa603973cebb00fbd72f1a7ff9ef1aeeb6df46735a6edcb344602157158fb62f2fca4f408619087ac9260eac567a1f4cde34242cfab9b87708505
befd729a4f4d8e5a3150c5fa63bbca6724b926df7e391de91c859969079a0219d9e6242672baf08636ec3f5cf8581025ea26171403cc5664aa5938d4fd77bdfa
d1ce72b7003ce7cc7918fcadd892739b4d4b433a2c1cf74acda77e7bd1d9fe4bf0694df911341876ce03b5c08da55f635f54e50839212e8680ed319819d12d57
7fbb8ea70ba662e440e0d2e47639fe9edc3defe6c1d83bd70d043a00a31659276d077d905c8bd1194c7bb4efaa06c9726e13fbf8c9b0e78f70afccd5099eb56b
4346b0f40688528d3229c37a2d4c5a94fc1603c9746ee143a44782b5fa0fd95bf0e34becbfcbaf5435a025ec2c16d35793fb74925da592ed3995835dd92c22e3
1d260763e909fdc4749871b60bad70e438a70371048c5140ab039677e0ae16c6a9bbab1c8507057af724784059bf8a10403fcea73d674bbcced53181176ce29f');

INSERT INTO public.smp_secuser VALUES ('id24', '2027-01-01 02:17:42.307073', 'admin', NULL, NULL, NULL, NULL, NULL, 'petr@example.org', 'petr@example.org', 'PBKDF2_SHA256_100000_48', '7e49986cbe88f259e4aa0c841dc5a93667c87a63e82db4cee528bf96a37f3f1a', 'a52966235ddf9e0ff96e528a1aa9ca4f8ecb33e13f08c2a2f026ca67c345b40c231036449c9e4007023d1515b55be468', 'Petr', 'Svoboda', '', 'en_US', NULL, 0, 0, false);
INSERT INTO public.smp_secuser VALUES ('id23', '2027-01-01 02:17:40.992765', 'admin', NULL, NULL, NULL, NULL, NULL, 'jana@example.org', 'jana@example.org', 'PBKDF2_SHA256_100000_48', '7e24c234c8a5e2ba8f159cfc455ed4b8257d89c39998fe90683f4ecbb5528d87', '6eecc2d71a8c24c9147ea59acb4ba6b28fdde32040ee45a6d16865e5edc7bbc451058245da79c31266dcf09fa9fc2e50', 'Jana', 'Nováková', '', 'en_US', '2027-01-01 02:17:51.14186', 1, 0, false);
INSERT INTO public.smp_secuser VALUES ('id25', '2027-01-01 02:17:43.638431', 'admin', NULL, NULL, '2027-01-01 02:18:21.386201', 'admin', NULL, 'old@example.org', 'old@example.org', 'PBKDF2_SHA256_100000_48', 'a988211b29886f91af997a88d0d17dc98fbbd9129ac9a0284c4d3bffd203e6cf', '2659d8206a5471f569c77545b08ee61c77ea37eabcc96c664231b5061fec791a12914ce9362ff9033eebb70337ef98f2', 'Old', 'User', '', 'en_US', NULL, 0, 0, false);
INSERT INTO public.smp_secuser VALUES ('admin', '2027-01-01 02:15:35.991587', NULL, NULL, NULL, NULL, NULL, NULL, 'admin@helger.com', 'admin@helger.com', 'PBKDF2_SHA256_100000_48', '4ec66a9aba9aabe8fcafc0f2595527d05e2144c4e868c3c4cd614683416314d4', '798e5bbc4abafccb53ed71f5b74084630cb0cb656aa0550ee4307a4a91275d8e0a44d1acd0fde352a2ecd0a2f78025e6', NULL, 'Administrator', NULL, 'en_US', '2027-01-01 02:19:23.132889', 5, 0, false);

INSERT INTO public.smp_secusergroup VALUES ('ugadmin', '2027-01-01 02:15:36.01152', NULL, '2027-01-01 02:17:40.997861', 'admin', NULL, NULL, NULL, 'Administrators', NULL, '["admin","id23"]', '["writablerestapi","config"]');
INSERT INTO public.smp_secusergroup VALUES ('ugwritablerestapi', '2027-01-01 02:15:36.060957', NULL, '2027-01-01 02:17:42.309755', 'admin', NULL, NULL, NULL, 'Writable REST API users', NULL, '["id24"]', '["writablerestapi"]');
INSERT INTO public.smp_secusergroup VALUES ('ugconfig', '2027-01-01 02:15:36.046099', NULL, '2027-01-01 02:17:43.641177', 'admin', NULL, NULL, NULL, 'Config user', NULL, '["id25"]', '["config"]');

INSERT INTO public.smp_secusertoken VALUES ('id26', '2027-01-01 02:17:44.925555', 'admin', NULL, NULL, NULL, NULL, NULL, '[{"token":"takeover-token-of-petr-0123456789","notbefore":"2027-01-01T02:17:44.92561807","revocation":{"revoked":false}}]', 'id24', NULL);

INSERT INTO public.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-b', NULL, NULL);
INSERT INTO public.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-a', '<Group xmlns="urn:example:ext"><Value a="1">Group ž</Value></Group>', '[{"type":"public","name":"region","value":"Vysočina"}]');
INSERT INTO public.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-c', NULL, NULL);

INSERT INTO public.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', '[{"Any":"<Info xmlns=\"urn:example:ext\"><Value a=\"1\">Info ž</Value></Info>"}]');
INSERT INTO public.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', NULL);
INSERT INTO public.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', NULL);
INSERT INTO public.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', NULL);

INSERT INTO public.smp_service_metadata_red VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'CN=PSM000002,O=Other,C=CZ', 'https://smp2.example.org/iso6523-actorid-upis%3A%3A9915%3Atakeover-a/services/busdox-docid-qns%3A%3Aurn%3Aoasis%3Anames%3Aspecification%3Aubl%3Aschema%3Axsd%3ACreditNote-2%3A%3ACreditNote%23%23urn%3Acen.eu%3Aen16931%3A2017%23compliant%23urn%3Afdc%3Apeppol.eu%3A2017%3Apoacc%3Abilling%3A3.0%3A%3A2.1', NULL, NULL);

INSERT INTO public.smp_settings VALUES ('latest-id', '40');
INSERT INTO public.smp_settings VALUES ('smp-rest-writable-api-disabled', 'false');
INSERT INTO public.smp_settings VALUES ('directory-enabled', 'true');
INSERT INTO public.smp_settings VALUES ('directory-required', 'false');
INSERT INTO public.smp_settings VALUES ('directory-auto-update', 'false');
INSERT INTO public.smp_settings VALUES ('directory-hostname', 'http://127.0.0.1:9');
INSERT INTO public.smp_settings VALUES ('sml-enabled', 'false');
INSERT INTO public.smp_settings VALUES ('sml-required', 'true');
INSERT INTO public.smp_settings VALUES ('smlinfo-id', NULL);

INSERT INTO public.smp_sys_message VALUES ('e', '2027-01-01 02:19:09.683329', 'Údržba v sobotu');

INSERT INTO public.smp_sys_migration VALUES ('ensure-transport-profiles-128', '2027-01-01 02:15:35.63082', true, NULL);

SELECT pg_catalog.setval('public.smp_audit_id_seq', 115, true);

ALTER TABLE ONLY public.flyway_schema_history
    ADD CONSTRAINT flyway_schema_history_pk PRIMARY KEY (installed_rank);

ALTER TABLE ONLY public.smp_access_point
    ADD CONSTRAINT smp_access_point_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_audit
    ADD CONSTRAINT smp_audit_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_bce
    ADD CONSTRAINT smp_bce_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_endpoint
    ADD CONSTRAINT smp_endpoint_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_long_running_job
    ADD CONSTRAINT smp_long_running_job_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_ownership
    ADD CONSTRAINT smp_ownership_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, username);

ALTER TABLE ONLY public.smp_pmigration
    ADD CONSTRAINT smp_pmigration_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_process
    ADD CONSTRAINT smp_process_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier);

ALTER TABLE ONLY public.smp_secrole
    ADD CONSTRAINT smp_secrole_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_sectotp
    ADD CONSTRAINT smp_sectotp_pkey PRIMARY KEY (userid);

ALTER TABLE ONLY public.smp_secuser
    ADD CONSTRAINT smp_secuser_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_secusergroup
    ADD CONSTRAINT smp_secusergroup_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_secusertoken
    ADD CONSTRAINT smp_secusertoken_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_service_group
    ADD CONSTRAINT smp_service_group_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier);

ALTER TABLE ONLY public.smp_service_metadata
    ADD CONSTRAINT smp_service_metadata_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier);

ALTER TABLE ONLY public.smp_service_metadata_red
    ADD CONSTRAINT smp_service_metadata_redirection_pkey PRIMARY KEY (documentidentifierscheme, businessidentifier, businessidentifierscheme, documentidentifier);

ALTER TABLE ONLY public.smp_settings
    ADD CONSTRAINT smp_settings_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_sml_info
    ADD CONSTRAINT smp_sml_info_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.smp_tprofile
    ADD CONSTRAINT smp_tprofile_pkey PRIMARY KEY (id);

ALTER TABLE ONLY public.tomcat_sessions
    ADD CONSTRAINT tomcat_sessions_pkey PRIMARY KEY (session_id);

CREATE INDEX flyway_schema_history_s_idx ON public.flyway_schema_history USING btree (success);

CREATE INDEX idx_app_name ON public.tomcat_sessions USING btree (app_name);

CREATE INDEX idx_smp_sys_migration_mid ON public.smp_sys_migration USING btree (migration_id);

CREATE INDEX ix_smp_audit_dt ON public.smp_audit USING btree (dt);

CREATE INDEX ix_smp_audit_userid ON public.smp_audit USING btree (userid);

CREATE INDEX ix_smp_bce_pid ON public.smp_bce USING btree (pid);

CREATE INDEX ix_smp_endpoint_accesspointid ON public.smp_endpoint USING btree (accesspointid);

CREATE INDEX ix_smp_endpoint_process ON public.smp_endpoint USING btree (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier);

CREATE INDEX ix_smp_endpoint_tprofile ON public.smp_endpoint USING btree (transportprofile);

CREATE INDEX ix_smp_long_running_job_jt ON public.smp_long_running_job USING btree (job_type);

CREATE INDEX ix_smp_ownership_username ON public.smp_ownership USING btree (username);

CREATE INDEX ix_smp_pmigration_dir_state ON public.smp_pmigration USING btree (direction, state);

CREATE INDEX ix_smp_pmigration_pid ON public.smp_pmigration USING btree (pid);

CREATE INDEX ix_smp_secuser_email ON public.smp_secuser USING btree (email);

CREATE INDEX ix_smp_secuser_loginname ON public.smp_secuser USING btree (loginname);

CREATE INDEX ix_smp_secusertoken_userid ON public.smp_secusertoken USING btree (userid);

CREATE INDEX ix_smp_smr_participant ON public.smp_service_metadata_red USING btree (businessidentifierscheme, businessidentifier);

CREATE UNIQUE INDEX ux_smp_access_point_name ON public.smp_access_point USING btree (name);

ALTER TABLE ONLY public.smp_endpoint
    ADD CONSTRAINT fk_smp_endpoint_documentidentifierscheme FOREIGN KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier) REFERENCES public.smp_process(businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY public.smp_ownership
    ADD CONSTRAINT fk_smp_ownership_id FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES public.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY public.smp_process
    ADD CONSTRAINT fk_smp_process_documentidentifierscheme FOREIGN KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier) REFERENCES public.smp_service_metadata(businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY public.smp_service_metadata_red
    ADD CONSTRAINT fk_smp_redirect_businessidentifier FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES public.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY public.smp_service_metadata
    ADD CONSTRAINT fk_smp_service_metadata_businessidentifier FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES public.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;
