-- A database of phoss-SMP 8.8.1 (schema "smp", smp.timezone=Europe/Vienna) with test data, made by its own administration and REST API (pg_dump of PostgreSQL 16).
CREATE SCHEMA smp;

CREATE TABLE smp.flyway_schema_history (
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

CREATE TABLE smp.smp_audit (
    id integer NOT NULL,
    dt timestamp without time zone NOT NULL,
    userid character varying(45) NOT NULL,
    actiontype character varying(10) NOT NULL,
    success boolean NOT NULL,
    action text
);

CREATE SEQUENCE smp.smp_audit_id_seq
    AS integer
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1;

ALTER SEQUENCE smp.smp_audit_id_seq OWNED BY smp.smp_audit.id;

CREATE TABLE smp.smp_bce (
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

CREATE TABLE smp.smp_endpoint (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    processidentifiertype character varying(25) NOT NULL,
    processidentifier character varying(200) NOT NULL,
    certificate text NOT NULL,
    endpointreference character varying(256) NOT NULL,
    minimumauthenticationlevel character varying(256) DEFAULT NULL::character varying,
    requirebusinesslevelsignature boolean NOT NULL,
    serviceactivationdate timestamp without time zone,
    servicedescription text NOT NULL,
    serviceexpirationdate timestamp without time zone,
    technicalcontacturl character varying(256) NOT NULL,
    technicalinformationurl character varying(256) DEFAULT NULL::character varying,
    transportprofile character varying(256) NOT NULL,
    extension text,
    id character varying(45) DEFAULT ''::character varying NOT NULL
);

CREATE TABLE smp.smp_long_running_job (
    id character varying(45) NOT NULL,
    start_dt timestamp without time zone NOT NULL,
    job_data text NOT NULL,
    job_type character varying(100)
);

CREATE TABLE smp.smp_ownership (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    username character varying(256) NOT NULL
);

CREATE TABLE smp.smp_pmigration (
    id character varying(45) NOT NULL,
    direction character varying(45) NOT NULL,
    state character varying(45) NOT NULL,
    pid character varying(255) NOT NULL,
    initdt timestamp without time zone NOT NULL,
    migkey character varying(45) NOT NULL
);

CREATE TABLE smp.smp_process (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    processidentifiertype character varying(25) NOT NULL,
    processidentifier character varying(200) NOT NULL,
    extension text
);

CREATE TABLE smp.smp_secrole (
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

CREATE TABLE smp.smp_sectotp (
    userid character varying(45) NOT NULL,
    secret character varying(128) NOT NULL,
    enabled boolean NOT NULL,
    regdt timestamp without time zone NOT NULL,
    lastslot bigint,
    reccodes character varying(4000)
);

COMMENT ON TABLE smp.smp_sectotp IS 'SMP User TOTP enrollments';

COMMENT ON COLUMN smp.smp_sectotp.userid IS 'The ID of the user this enrollment belongs to';

COMMENT ON COLUMN smp.smp_sectotp.secret IS 'The Base32 encoded shared secret';

COMMENT ON COLUMN smp.smp_sectotp.enabled IS 'Was the enrollment confirmed by the user?';

COMMENT ON COLUMN smp.smp_sectotp.regdt IS 'The date and time the enrollment was created';

COMMENT ON COLUMN smp.smp_sectotp.lastslot IS 'The last successfully used TOTP time slot';

COMMENT ON COLUMN smp.smp_sectotp.reccodes IS 'The newline separated hashes of the unused recovery codes';

CREATE TABLE smp.smp_secuser (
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

CREATE TABLE smp.smp_secusergroup (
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

CREATE TABLE smp.smp_secusertoken (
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

CREATE TABLE smp.smp_service_group (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    extension text,
    customproperties text
);

CREATE TABLE smp.smp_service_metadata (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    extension text
);

CREATE TABLE smp.smp_service_metadata_red (
    businessidentifierscheme character varying(25) NOT NULL,
    businessidentifier character varying(135) NOT NULL,
    documentidentifierscheme character varying(25) NOT NULL,
    documentidentifier character varying(500) NOT NULL,
    certificateuid character varying(256) DEFAULT NULL::character varying,
    redirectionurl text NOT NULL,
    extension text,
    certificate text
);

CREATE TABLE smp.smp_settings (
    id character varying(45) NOT NULL,
    value character varying(500)
);

COMMENT ON COLUMN smp.smp_settings.id IS 'Internal ID';

COMMENT ON COLUMN smp.smp_settings.value IS 'The action and arguments that were performed';

CREATE TABLE smp.smp_sml_info (
    id character varying(45) NOT NULL,
    displayname character varying(256) NOT NULL,
    dnszone character varying(256) NOT NULL,
    serviceurl character varying(500) NOT NULL,
    managesmp character varying(256) NOT NULL,
    manageparticipant character varying(256) NOT NULL,
    clientcert boolean NOT NULL
);

CREATE TABLE smp.smp_sys_message (
    messagetype character varying(1) NOT NULL,
    lastupdate timestamp without time zone,
    message text
);

CREATE TABLE smp.smp_sys_migration (
    migration_id character varying(256) NOT NULL,
    execution_dt timestamp without time zone NOT NULL,
    success boolean NOT NULL,
    error_msg text
);

CREATE TABLE smp.smp_tprofile (
    id character varying(45) NOT NULL,
    name text NOT NULL,
    deprecated boolean NOT NULL
);

CREATE TABLE smp.tomcat_sessions (
    session_id character varying(100) NOT NULL,
    valid_session character(1) DEFAULT '1'::bpchar NOT NULL,
    max_inactive integer NOT NULL,
    last_access bigint NOT NULL,
    app_name character varying(255),
    session_data bytea
);

COMMENT ON TABLE smp.tomcat_sessions IS 'Tomcat Persistent Session Storage';

ALTER TABLE ONLY smp.smp_audit ALTER COLUMN id SET DEFAULT nextval('smp.smp_audit_id_seq'::regclass);

INSERT INTO smp.flyway_schema_history VALUES (1, '1', 'InitDatabase-5.2-PostgreSQL', 'SQL', 'V1__InitDatabase-5.2-PostgreSQL.sql', 1019240535, 'postgres', '2027-01-01 03:15:34.608417', 63, true);
INSERT INTO smp.flyway_schema_history VALUES (2, '2', 'MigrateDBUsersToPhotonUsers', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V2__MigrateDBUsersToPhotonUsers', NULL, 'postgres', '2027-01-01 03:15:34.818299', 13, true);
INSERT INTO smp.flyway_schema_history VALUES (3, '3', 'ParticipantMigration-PostgreSQL', 'SQL', 'V3__ParticipantMigration-PostgreSQL.sql', -1346629445, 'postgres', '2027-01-01 03:15:34.850286', 8, true);
INSERT INTO smp.flyway_schema_history VALUES (4, '4', 'TransportProfile-PostgreSQL', 'SQL', 'V4__TransportProfile-PostgreSQL.sql', 1726058668, 'postgres', '2027-01-01 03:15:34.869263', 7, true);
INSERT INTO smp.flyway_schema_history VALUES (5, '5', 'MigrateTransportProfilesToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V5__MigrateTransportProfilesToDB', NULL, 'postgres', '2027-01-01 03:15:34.887167', 49, true);
INSERT INTO smp.flyway_schema_history VALUES (6, '6', 'Audit-PostgreSQL', 'SQL', 'V6__Audit-PostgreSQL.sql', -1348807025, 'postgres', '2027-01-01 03:15:34.955687', 7, true);
INSERT INTO smp.flyway_schema_history VALUES (7, '7', 'Role-PostgreSQL', 'SQL', 'V7__Role-PostgreSQL.sql', -1831128373, 'postgres', '2027-01-01 03:15:34.97412', 10, true);
INSERT INTO smp.flyway_schema_history VALUES (8, '8', 'User-PostgreSQL', 'SQL', 'V8__User-PostgreSQL.sql', 764007156, 'postgres', '2027-01-01 03:15:34.994906', 13, true);
INSERT INTO smp.flyway_schema_history VALUES (9, '9', 'UserGroup-PostgreSQL', 'SQL', 'V9__UserGroup-PostgreSQL.sql', 1630733546, 'postgres', '2027-01-01 03:15:35.016974', 13, true);
INSERT INTO smp.flyway_schema_history VALUES (10, '10', 'MigrateRolesToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V10__MigrateRolesToDB', NULL, 'postgres', '2027-01-01 03:15:35.040362', 2, true);
INSERT INTO smp.flyway_schema_history VALUES (11, '11', 'MigrateUsersToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V11__MigrateUsersToDB', NULL, 'postgres', '2027-01-01 03:15:35.047566', 3, true);
INSERT INTO smp.flyway_schema_history VALUES (12, '12', 'MigrateUserGroupsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V12__MigrateUserGroupsToDB', NULL, 'postgres', '2027-01-01 03:15:35.060854', 5, true);
INSERT INTO smp.flyway_schema_history VALUES (13, '13', 'Settings-PostgreSQL', 'SQL', 'V13__Settings-PostgreSQL.sql', -1264263382, 'postgres', '2027-01-01 03:15:35.070173', 7, true);
INSERT INTO smp.flyway_schema_history VALUES (14, '14', 'MigrateSettingsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V14__MigrateSettingsToDB', NULL, 'postgres', '2027-01-01 03:15:35.083935', 2, true);
INSERT INTO smp.flyway_schema_history VALUES (15, '15', 'MigrateDBUsersToPhotonUsers', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V15__MigrateDBUsersToPhotonUsers', NULL, 'postgres', '2027-01-01 03:15:35.090709', 34, true);
INSERT INTO smp.flyway_schema_history VALUES (16, '16', 'RedirectionRename-PostgreSQL', 'SQL', 'V16__RedirectionRename-PostgreSQL.sql', 1908044272, 'postgres', '2027-01-01 03:15:35.12984', 4, true);
INSERT INTO smp.flyway_schema_history VALUES (17, '17', 'SecUserTypeChange-PostgreSQL', 'SQL', 'V17__SecUserTypeChange-PostgreSQL.sql', -244575811, 'postgres', '2027-01-01 03:15:35.139519', 15, true);
INSERT INTO smp.flyway_schema_history VALUES (18, '18', 'BCEAddNames-PostgreSQL', 'SQL', 'V18__BCEAddNames-PostgreSQL.sql', 1779173188, 'postgres', '2027-01-01 03:15:35.163216', 4, true);
INSERT INTO smp.flyway_schema_history VALUES (19, '19', 'RedirectionUrlLength-PostgreSQL', 'SQL', 'V19__RedirectionUrlLength-PostgreSQL.sql', -155351044, 'postgres', '2027-01-01 03:15:35.172016', 3, true);
INSERT INTO smp.flyway_schema_history VALUES (20, '20', 'UserToken-PostgreSQL', 'SQL', 'V20__UserToken-PostgreSQL.sql', 1425535207, 'postgres', '2027-01-01 03:15:35.181252', 3, true);
INSERT INTO smp.flyway_schema_history VALUES (21, '21', 'MigrateUserTokensToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V21__MigrateUserTokensToDB', NULL, 'postgres', '2027-01-01 03:15:35.19069', 4, true);
INSERT INTO smp.flyway_schema_history VALUES (22, '22', 'ServiceGroupMaxLenChange-PostgreSQL', 'SQL', 'V22__ServiceGroupMaxLenChange-PostgreSQL.sql', -260629040, 'postgres', '2027-01-01 03:15:35.199413', 14, true);
INSERT INTO smp.flyway_schema_history VALUES (23, '23', 'TomcatSession-PostgreSQL', 'SQL', 'V23__TomcatSession-PostgreSQL.sql', -457374953, 'postgres', '2027-01-01 03:15:35.217365', 11, true);
INSERT INTO smp.flyway_schema_history VALUES (24, '24', 'SMLInfo-PostgreSQL', 'SQL', 'V24__SMLInfo-PostgreSQL.sql', 1251669873, 'postgres', '2027-01-01 03:15:35.236556', 16, true);
INSERT INTO smp.flyway_schema_history VALUES (25, '25', 'MigrateSMLInfoToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V25__MigrateSMLInfoToDB', NULL, 'postgres', '2027-01-01 03:15:35.270116', 4, true);
INSERT INTO smp.flyway_schema_history VALUES (26, '26', 'SysMigration-PostgreSQL', 'SQL', 'V26__SysMigration-PostgreSQL.sql', 359803905, 'postgres', '2027-01-01 03:15:35.284425', 5, true);
INSERT INTO smp.flyway_schema_history VALUES (27, '27', 'MigrateSystemMigrationsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V27__MigrateSystemMigrationsToDB', NULL, 'postgres', '2027-01-01 03:15:35.296676', 4, true);
INSERT INTO smp.flyway_schema_history VALUES (28, '28', 'SysMessage-PostgreSQL', 'SQL', 'V28__SysMessage-PostgreSQL.sql', 660914440, 'postgres', '2027-01-01 03:15:35.304518', 3, true);
INSERT INTO smp.flyway_schema_history VALUES (29, '29', 'MigrateSystemMessageToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V29__MigrateSystemMessageToDB', NULL, 'postgres', '2027-01-01 03:15:35.312312', 2, true);
INSERT INTO smp.flyway_schema_history VALUES (30, '30', 'LongRunningJob-PostgreSQL', 'SQL', 'V30__LongRunningJob-PostgreSQL.sql', 150825162, 'postgres', '2027-01-01 03:15:35.317074', 5, true);
INSERT INTO smp.flyway_schema_history VALUES (31, '31', 'MigrateLongRunningJobsToDB', 'JDBC', 'com.helger.phoss.smp.backend.sql.migration.V31__MigrateLongRunningJobsToDB', NULL, 'postgres', '2027-01-01 03:15:35.325414', 1, true);
INSERT INTO smp.flyway_schema_history VALUES (32, '32', 'ServiceGroupCustomProperties-PostgreSQL', 'SQL', 'V32__ServiceGroupCustomProperties-PostgreSQL.sql', 1511051950, 'postgres', '2027-01-01 03:15:35.328976', 3, true);
INSERT INTO smp.flyway_schema_history VALUES (33, '33', 'EndpointID-PostgreSQL', 'SQL', 'V33__EndpointID-PostgreSQL.sql', 1116239569, 'postgres', '2027-01-01 03:15:35.335994', 7, true);
INSERT INTO smp.flyway_schema_history VALUES (34, '34', 'LongRunningJobColumnLength-PostgreSQL', 'SQL', 'V34__LongRunningJobColumnLength-PostgreSQL.sql', 80611458, 'postgres', '2027-01-01 03:15:35.346202', 1, true);
INSERT INTO smp.flyway_schema_history VALUES (35, '35', 'LongRunningJobType-PostgreSQL', 'SQL', 'V35__LongRunningJobType-PostgreSQL.sql', -383700063, 'postgres', '2027-01-01 03:15:35.349405', 2, true);
INSERT INTO smp.flyway_schema_history VALUES (36, '36', 'UserIDMaxLenChange-PostgreSQL', 'SQL', 'V36__UserIDMaxLenChange-PostgreSQL.sql', 1717067903, 'postgres', '2027-01-01 03:15:35.353834', 8, true);
INSERT INTO smp.flyway_schema_history VALUES (37, '37', 'UserTotp-PostgreSQL', 'SQL', 'V37__UserTotp-PostgreSQL.sql', 1178853892, 'postgres', '2027-01-01 03:15:35.364756', 7, true);
INSERT INTO smp.flyway_schema_history VALUES (38, '38', 'MissingIndexes-PostgreSQL', 'SQL', 'V38__MissingIndexes-PostgreSQL.sql', -1539841905, 'postgres', '2027-01-01 03:15:35.375185', 16, true);
INSERT INTO smp.flyway_schema_history VALUES (39, '39', 'NullableColumns-PostgreSQL', 'SQL', 'V39__NullableColumns-PostgreSQL.sql', 476678453, 'postgres', '2027-01-01 03:15:35.400943', 7, true);

INSERT INTO smp.smp_audit VALUES (1, '2027-01-01 03:15:35.575433', '$GUEST$', 'create', true, '{"systemmigrationresult":["ensure-transport-profiles-128",true,null]}');
INSERT INTO smp.smp_audit VALUES (2, '2027-01-01 03:15:35.577292', '$GUEST$', 'execute', true, '{"sql-migration-success":["7","Role-PostgreSQL","V7__Role-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V7__Role-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (3, '2027-01-01 03:15:35.577315', '$GUEST$', 'execute', true, '{"sql-migration-success":["8","User-PostgreSQL","V8__User-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V8__User-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (4, '2027-01-01 03:15:35.577718', '$GUEST$', 'execute', true, '{"sql-migration-success":["9","UserGroup-PostgreSQL","V9__UserGroup-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V9__UserGroup-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (5, '2027-01-01 03:15:35.581066', '$GUEST$', 'execute', true, '{"sql-migration-success":["11","MigrateUsersToDB","com.helger.phoss.smp.backend.sql.migration.V11__MigrateUsersToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (6, '2027-01-01 03:15:35.581808', '$GUEST$', 'execute', true, '{"sql-migration-success":["12","MigrateUserGroupsToDB","com.helger.phoss.smp.backend.sql.migration.V12__MigrateUserGroupsToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (7, '2027-01-01 03:15:35.583292', '$GUEST$', 'execute', true, '{"sql-migration-success":["13","Settings-PostgreSQL","V13__Settings-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V13__Settings-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (8, '2027-01-01 03:15:35.581012', '$GUEST$', 'execute', true, '{"sql-migration-success":["10","MigrateRolesToDB","com.helger.phoss.smp.backend.sql.migration.V10__MigrateRolesToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (9, '2027-01-01 03:15:35.584698', '$GUEST$', 'execute', true, '{"sql-migration-success":["14","MigrateSettingsToDB","com.helger.phoss.smp.backend.sql.migration.V14__MigrateSettingsToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (10, '2027-01-01 03:15:35.584758', '$GUEST$', 'execute', true, '{"sql-migration-success":["15","MigrateDBUsersToPhotonUsers","com.helger.phoss.smp.backend.sql.migration.V15__MigrateDBUsersToPhotonUsers","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (11, '2027-01-01 03:15:35.585279', '$GUEST$', 'execute', true, '{"sql-migration-success":["16","RedirectionRename-PostgreSQL","V16__RedirectionRename-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V16__RedirectionRename-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (12, '2027-01-01 03:15:35.585724', '$GUEST$', 'execute', true, '{"sql-migration-success":["17","SecUserTypeChange-PostgreSQL","V17__SecUserTypeChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V17__SecUserTypeChange-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (13, '2027-01-01 03:15:35.586775', '$GUEST$', 'execute', true, '{"sql-migration-success":["20","UserToken-PostgreSQL","V20__UserToken-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V20__UserToken-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (14, '2027-01-01 03:15:35.586383', '$GUEST$', 'execute', true, '{"sql-migration-success":["18","BCEAddNames-PostgreSQL","V18__BCEAddNames-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V18__BCEAddNames-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (15, '2027-01-01 03:15:35.586514', '$GUEST$', 'execute', true, '{"sql-migration-success":["19","RedirectionUrlLength-PostgreSQL","V19__RedirectionUrlLength-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V19__RedirectionUrlLength-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (16, '2027-01-01 03:15:35.588426', '$GUEST$', 'execute', true, '{"sql-migration-success":["21","MigrateUserTokensToDB","com.helger.phoss.smp.backend.sql.migration.V21__MigrateUserTokensToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (17, '2027-01-01 03:15:35.58974', '$GUEST$', 'execute', true, '{"sql-migration-success":["22","ServiceGroupMaxLenChange-PostgreSQL","V22__ServiceGroupMaxLenChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V22__ServiceGroupMaxLenChange-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (18, '2027-01-01 03:15:35.592917', '$GUEST$', 'execute', true, '{"sql-migration-success":["25","MigrateSMLInfoToDB","com.helger.phoss.smp.backend.sql.migration.V25__MigrateSMLInfoToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (19, '2027-01-01 03:15:35.592905', '$GUEST$', 'execute', true, '{"sql-migration-success":["24","SMLInfo-PostgreSQL","V24__SMLInfo-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V24__SMLInfo-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (20, '2027-01-01 03:15:35.591633', '$GUEST$', 'execute', true, '{"sql-migration-success":["23","TomcatSession-PostgreSQL","V23__TomcatSession-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V23__TomcatSession-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (21, '2027-01-01 03:15:35.593907', '$GUEST$', 'execute', true, '{"sql-migration-success":["26","SysMigration-PostgreSQL","V26__SysMigration-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V26__SysMigration-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (22, '2027-01-01 03:15:35.594556', '$GUEST$', 'execute', true, '{"sql-migration-success":["27","MigrateSystemMigrationsToDB","com.helger.phoss.smp.backend.sql.migration.V27__MigrateSystemMigrationsToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (23, '2027-01-01 03:15:35.594714', '$GUEST$', 'execute', true, '{"sql-migration-success":["28","SysMessage-PostgreSQL","V28__SysMessage-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V28__SysMessage-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (24, '2027-01-01 03:15:35.595871', '$GUEST$', 'execute', true, '{"sql-migration-success":["30","LongRunningJob-PostgreSQL","V30__LongRunningJob-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V30__LongRunningJob-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (25, '2027-01-01 03:15:35.595531', '$GUEST$', 'execute', true, '{"sql-migration-success":["29","MigrateSystemMessageToDB","com.helger.phoss.smp.backend.sql.migration.V29__MigrateSystemMessageToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (27, '2027-01-01 03:15:35.596795', '$GUEST$', 'execute', true, '{"sql-migration-success":["31","MigrateLongRunningJobsToDB","com.helger.phoss.smp.backend.sql.migration.V31__MigrateLongRunningJobsToDB","JDBC","/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar"]}');
INSERT INTO smp.smp_audit VALUES (26, '2027-01-01 03:15:35.596879', '$GUEST$', 'execute', true, '{"sql-migration-success":["32","ServiceGroupCustomProperties-PostgreSQL","V32__ServiceGroupCustomProperties-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V32__ServiceGroupCustomProperties-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (30, '2027-01-01 03:15:35.600749', '$GUEST$', 'execute', true, '{"sql-migration-success":["36","UserIDMaxLenChange-PostgreSQL","V36__UserIDMaxLenChange-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V36__UserIDMaxLenChange-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (28, '2027-01-01 03:15:35.597819', '$GUEST$', 'execute', true, '{"sql-migration-success":["33","EndpointID-PostgreSQL","V33__EndpointID-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V33__EndpointID-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (31, '2027-01-01 03:15:35.600497', '$GUEST$', 'execute', true, '{"sql-migration-success":["35","LongRunningJobType-PostgreSQL","V35__LongRunningJobType-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V35__LongRunningJobType-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (32, '2027-01-01 03:15:35.601527', '$GUEST$', 'execute', true, '{"sql-migration-success":["37","UserTotp-PostgreSQL","V37__UserTotp-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V37__UserTotp-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (33, '2027-01-01 03:15:35.602176', '$GUEST$', 'execute', true, '{"sql-migration-success":["38","MissingIndexes-PostgreSQL","V38__MissingIndexes-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V38__MissingIndexes-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (34, '2027-01-01 03:15:35.602799', '$GUEST$', 'execute', true, '{"sql-migration-success":["39","NullableColumns-PostgreSQL","V39__NullableColumns-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V39__NullableColumns-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (29, '2027-01-01 03:15:35.60021', '$GUEST$', 'execute', true, '{"sql-migration-success":["34","LongRunningJobColumnLength-PostgreSQL","V34__LongRunningJobColumnLength-PostgreSQL.sql","SQL","/home/user/scratch/file:/home/user/scratch/r881-tc/webapps/ROOT/WEB-INF/lib/phoss-smp-backend-sql-8.8.1.jar!/db/migrate-postgresql/V34__LongRunningJobColumnLength-PostgreSQL.sql"]}');
INSERT INTO smp.smp_audit VALUES (35, '2027-01-01 03:15:35.921952', '$GUEST$', 'create', true, '{"user":["admin","admin@helger.com","admin@helger.com",null,"Administrator",null,"en_US",{},false,"predefined"]}');
INSERT INTO smp.smp_audit VALUES (36, '2027-01-01 03:15:35.927581', '$GUEST$', 'create', true, '{"role":["config","Config user",null,"predefined"]}');
INSERT INTO smp.smp_audit VALUES (37, '2027-01-01 03:15:35.932008', '$GUEST$', 'create', true, '{"role":["writablerestapi","Writable REST API access",null,"predefined"]}');
INSERT INTO smp.smp_audit VALUES (38, '2027-01-01 03:15:35.935515', '$GUEST$', 'create', true, '{"usergroup":["ugadmin","Administrators",null,{},"predefined"]}');
INSERT INTO smp.smp_audit VALUES (39, '2027-01-01 03:15:35.938977', '$GUEST$', 'modify', true, '{"usergroup":["assign-user","ugadmin","admin"]}');
INSERT INTO smp.smp_audit VALUES (40, '2027-01-01 03:15:35.943466', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugadmin","config"]}');
INSERT INTO smp.smp_audit VALUES (41, '2027-01-01 03:15:35.950731', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugadmin","writablerestapi"]}');
INSERT INTO smp.smp_audit VALUES (42, '2027-01-01 03:15:35.953906', '$GUEST$', 'create', true, '{"usergroup":["ugconfig","Config user",null,{},"predefined"]}');
INSERT INTO smp.smp_audit VALUES (43, '2027-01-01 03:15:35.955513', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugconfig","config"]}');
INSERT INTO smp.smp_audit VALUES (44, '2027-01-01 03:15:35.9615', '$GUEST$', 'create', true, '{"usergroup":["ugwritablerestapi","Writable REST API users",null,{},"predefined"]}');
INSERT INTO smp.smp_audit VALUES (45, '2027-01-01 03:15:35.964064', '$GUEST$', 'modify', true, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi"]}');
INSERT INTO smp.smp_audit VALUES (46, '2027-01-01 03:16:10.592694', 'admin', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-a","admin","<Group xmlns=\"urn:example:ext\"><Value a=\"1\">Group ž</Value></Group>",true]}');
INSERT INTO smp.smp_audit VALUES (47, '2027-01-01 03:16:10.674489', 'admin', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-b","admin",null,true]}');
INSERT INTO smp.smp_audit VALUES (48, '2027-01-01 03:16:10.789003', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-a-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-a","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1",["[[SMPProcess@0x53afb87c: Extensions=[SMPExtensionList@0x0c7ed221: Extensions=[[SMPExtension@0x40e68a10: Any=[Process: null]]]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x5e923113: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:2017:poacc:billing:01:1.0]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x70d00ee5: Extensions=[SMPExtensionList@0x0a453504: Extensions=[[SMPExtension@0x7e878856: Any=[End: null]]]]]; ID=id0; TransportProfile=peppol-transport-as4-v2_0; EndpointReference=https://ap.example.org/as4; RequireBusinessLevelSignature=true; MinimumAuthenticationLevel=2; ServiceActivationDate=2026-01-15T08:30; ServiceExpirationDate=2029-07-31T22:00Z; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=https://example.org/info]], bdxr-transport-ebms3-as4-v1p0=[[[SMPEndpoint@0x3152343c: Extensions=[SMPExtensionList@0x4105a3d5: Extensions=[]]]; ID=id1; TransportProfile=bdxr-transport-ebms3-as4-v1p0; EndpointReference=https://ap.example.org/cef; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]","[[SMPProcess@0x62cb53e4: Extensions=[SMPExtensionList@0x204ca2d3: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x009f8132: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x6ce891ff: Extensions=[SMPExtensionList@0x5484bbf5: Extensions=[]]]; ID=id2; TransportProfile=peppol-transport-as4-v2_0; EndpointReference=https://ap.example.org/second; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],"[{\"Any\":\"<Info xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Info ž</Value></Info>\"}]"]}');
INSERT INTO smp.smp_audit VALUES (49, '2027-01-01 03:16:10.844802', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-b-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-b","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1",["[[SMPProcess@0x1231fa55: Extensions=[SMPExtensionList@0x0326728b: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x454353da: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:2017:poacc:billing:01:1.0]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x6bc428bd: Extensions=[SMPExtensionList@0x76ba94c2: Extensions=[]]]; ID=id3; TransportProfile=peppol-transport-as4-v2_0; EndpointReference=https://ap.example.org/main; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=2026-10-25T00:30Z; ServiceExpirationDate=null; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO smp.smp_audit VALUES (50, '2027-01-01 03:16:10.905346', 'admin', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-b-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1","iso6523-actorid-upis::9915:takeover-b","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1",["[[SMPProcess@0x79784666: Extensions=[SMPExtensionList@0x7c555635: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x16a391c9: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x76f32317: Extensions=[SMPExtensionList@0x4d8310d9: Extensions=[]]]; ID=id4; TransportProfile=peppol-transport-as4-v2_0; EndpointReference=https://ap.example.org/orders; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO smp.smp_audit VALUES (51, '2027-01-01 03:16:10.969312', 'admin', 'create', true, '{"smpredirect":["iso6523-actorid-upis::9915:takeover-a-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","iso6523-actorid-upis::9915:takeover-a","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1","https://smp2.example.org/iso6523-actorid-upis%3A%3A9915%3Atakeover-a/services/busdox-docid-qns%3A%3Aurn%3Aoasis%3Anames%3Aspecification%3Aubl%3Aschema%3Axsd%3ACreditNote-2%3A%3ACreditNote%23%23urn%3Acen.eu%3Aen16931%3A2017%23compliant%23urn%3Afdc%3Apeppol.eu%3A2017%3Apoacc%3Abilling%3A3.0%3A%3A2.1","CN=PSM000002,O=Other,C=CZ",null,null]}');
INSERT INTO smp.smp_audit VALUES (52, '2027-01-01 03:16:11.117306', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO smp.smp_audit VALUES (53, '2027-01-01 03:16:20.796716', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO smp.smp_audit VALUES (54, '2027-01-01 03:16:21.713336', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (55, '2027-01-01 03:16:21.7164', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (56, '2027-01-01 03:16:28.947553', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (57, '2027-01-01 03:16:28.948904', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (58, '2027-01-01 03:16:28.949963', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (59, '2027-01-01 03:16:28.951432', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (60, '2027-01-01 03:16:38.440087', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO smp.smp_audit VALUES (61, '2027-01-01 03:16:38.926641', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (62, '2027-01-01 03:16:38.92781', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (63, '2027-01-01 03:16:38.929093', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (64, '2027-01-01 03:16:38.930451', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (65, '2027-01-01 03:16:55.575468', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (66, '2027-01-01 03:16:55.577618', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (67, '2027-01-01 03:16:55.578986', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (68, '2027-01-01 03:16:55.58109', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (69, '2027-01-01 03:17:00.927791', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (70, '2027-01-01 03:17:00.929518', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (71, '2027-01-01 03:17:00.930871', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (72, '2027-01-01 03:17:00.933118', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (73, '2027-01-01 03:17:02.252558', 'admin', 'create', true, '{"user":["id5","jana@example.org","jana@example.org","Jana","Nováková","","en_US",{},false,"custom"]}');
INSERT INTO smp.smp_audit VALUES (74, '2027-01-01 03:17:02.254942', 'admin', 'modify', true, '{"usergroup":["assign-user","ugadmin","id5"]}');
INSERT INTO smp.smp_audit VALUES (75, '2027-01-01 03:17:03.593244', 'admin', 'create', true, '{"user":["id6","petr@example.org","petr@example.org","Petr","Svoboda","","en_US",{},false,"custom"]}');
INSERT INTO smp.smp_audit VALUES (76, '2027-01-01 03:17:03.596102', 'admin', 'modify', true, '{"usergroup":["assign-user","ugwritablerestapi","id6"]}');
INSERT INTO smp.smp_audit VALUES (77, '2027-01-01 03:17:04.936843', 'admin', 'create', true, '{"user":["id7","old@example.org","old@example.org","Old","User","","en_US",{},false,"custom"]}');
INSERT INTO smp.smp_audit VALUES (78, '2027-01-01 03:17:04.940201', 'admin', 'modify', true, '{"usergroup":["assign-user","ugconfig","id7"]}');
INSERT INTO smp.smp_audit VALUES (79, '2027-01-01 03:17:06.222669', 'admin', 'create', true, '{"usertoken":["id8",{},"id6",null]}');
INSERT INTO smp.smp_audit VALUES (80, '2027-01-01 03:17:07.5937', 'id5', 'execute', true, '{"login-user":["id5","jana@example.org"]}');
INSERT INTO smp.smp_audit VALUES (81, '2027-01-01 03:17:07.596618', 'id5', 'modify', true, '{"user":["update-last-login","id5"]}');
INSERT INTO smp.smp_audit VALUES (82, '2027-01-01 03:17:18.277074', '$GUEST$', 'execute', true, '{"logout":["id5"]}');
INSERT INTO smp.smp_audit VALUES (83, '2027-01-01 03:17:18.285212', '$GUEST$', 'execute', true, '{"logout-in-login":["id5"]}');
INSERT INTO smp.smp_audit VALUES (84, '2027-01-01 03:17:18.286756', 'id5', 'execute', true, '{"login-user":["id5","jana@example.org"]}');
INSERT INTO smp.smp_audit VALUES (85, '2027-01-01 03:17:18.28891', 'id5', 'modify', true, '{"user":["update-last-login","id5"]}');
INSERT INTO smp.smp_audit VALUES (86, '2027-01-01 03:17:29.866706', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (87, '2027-01-01 03:17:29.869657', '$GUEST$', 'execute', true, '{"logout":["id5"]}');
INSERT INTO smp.smp_audit VALUES (88, '2027-01-01 03:17:36.432594', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO smp.smp_audit VALUES (89, '2027-01-01 03:17:37.794937', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (90, '2027-01-01 03:17:37.797254', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (91, '2027-01-01 03:17:37.80039', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (92, '2027-01-01 03:17:37.805666', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (93, '2027-01-01 03:17:38.706548', 'admin', 'create', true, '{"smpbusinesscard":["iso6523-actorid-upis::9915:takeover-a",1]}');
INSERT INTO smp.smp_audit VALUES (94, '2027-01-01 03:17:38.773327', 'admin', 'modify', true, '{"smpservicegroup":["set-all","iso6523-actorid-upis::9915:takeover-a","admin","[{\"Any\":\"<Group xmlns=\\\"urn:example:ext\\\"><Value a=\\\"1\\\">Group ž</Value></Group>\"}]"]}');
INSERT INTO smp.smp_audit VALUES (95, '2027-01-01 03:17:46.626593', 'id5', 'execute', true, '{"login-user":["id5","jana@example.org"]}');
INSERT INTO smp.smp_audit VALUES (96, '2027-01-01 03:17:46.630513', 'id5', 'modify', true, '{"user":["update-last-login","id5"]}');
INSERT INTO smp.smp_audit VALUES (97, '2027-01-01 03:17:47.852748', 'id5', 'create', true, '{"SmpUserTotp":["id5"]}');
INSERT INTO smp.smp_audit VALUES (98, '2027-01-01 03:17:49.252357', 'id5', 'modify', true, '{"SmpUserTotp":["set-last-used-time-slot","id5",59958995]}');
INSERT INTO smp.smp_audit VALUES (99, '2027-01-01 03:17:49.255264', 'id5', 'modify', true, '{"SmpUserTotp":["set-enabled","id5",true]}');
INSERT INTO smp.smp_audit VALUES (100, '2027-01-01 03:17:49.258638', 'id5', 'modify', true, '{"SmpUserTotp":["set-recovery-codes","id5",10]}');
INSERT INTO smp.smp_audit VALUES (101, '2027-01-01 03:18:10.246308', 'id6', 'create', true, '{"smpservicegroup":["iso6523-actorid-upis::9915:takeover-c","id6",null,true]}');
INSERT INTO smp.smp_audit VALUES (102, '2027-01-01 03:18:10.287711', 'id6', 'create', true, '{"smpserviceinformation":["iso6523-actorid-upis::9915:takeover-c-busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1","iso6523-actorid-upis::9915:takeover-c","busdox-docid-qns::urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1",["[[SMPProcess@0x3bcbf4b9: Extensions=[SMPExtensionList@0x69da9f54: Extensions=[]]]; ProcessIdentifier=[PeppolProcessIdentifier@0x1ccca069: Scheme=cenbii-procid-ubl; Value=urn:fdc:peppol.eu:poacc:bis:order_only:3]; Endpoints={peppol-transport-as4-v2_0=[[[SMPEndpoint@0x0fac2b99: Extensions=[SMPExtensionList@0x6ba668e9: Extensions=[]]]; ID=id23; TransportProfile=peppol-transport-as4-v2_0; EndpointReference=https://ap.example.org/c; RequireBusinessLevelSignature=false; MinimumAuthenticationLevel=null; ServiceActivationDate=null; ServiceExpirationDate=null; Certificate=MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit; ServiceDescription=Účetní služba & příjem; TechnicalContactUrl=https://example.org/contact; TechnicalInformationUrl=null]]}]"],null]}');
INSERT INTO smp.smp_audit VALUES (103, '2027-01-01 03:18:20.091379', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (104, '2027-01-01 03:18:20.094081', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (105, '2027-01-01 03:18:21.354092', 'admin', 'delete', true, '{"user":["id7"]}');
INSERT INTO smp.smp_audit VALUES (106, '2027-01-01 03:18:21.354938', 'admin', 'execute', true, '{"logout":["id7","user-not-logged-in"]}');
INSERT INTO smp.smp_audit VALUES (107, '2027-01-01 03:18:54.460693', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (108, '2027-01-01 03:18:54.462593', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (109, '2027-01-01 03:18:54.46379', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (110, '2027-01-01 03:18:54.467711', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (111, '2027-01-01 03:19:07.24155', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (112, '2027-01-01 03:19:07.242817', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (113, '2027-01-01 03:19:07.244072', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (114, '2027-01-01 03:19:07.245788', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (115, '2027-01-01 03:19:09.739065', 'admin', 'execute', true, '{"update-system-message":["ERROR","Údržba v sobotu"]}');
INSERT INTO smp.smp_audit VALUES (116, '2027-01-01 03:19:23.12647', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (117, '2027-01-01 03:19:23.127856', '$GUEST$', 'execute', true, '{"logout-in-login":["admin"]}');
INSERT INTO smp.smp_audit VALUES (118, '2027-01-01 03:19:23.12956', 'admin', 'execute', true, '{"login-user":["admin","admin@helger.com"]}');
INSERT INTO smp.smp_audit VALUES (119, '2027-01-01 03:19:23.131545', 'admin', 'modify', true, '{"user":["update-last-login","admin"]}');
INSERT INTO smp.smp_audit VALUES (120, '2027-01-01 03:19:26.274271', '$GUEST$', 'execute', true, '{"logout":["id5"]}');
INSERT INTO smp.smp_audit VALUES (121, '2027-01-01 03:19:26.277243', '$GUEST$', 'execute', true, '{"logout":["admin"]}');
INSERT INTO smp.smp_audit VALUES (122, '2027-01-01 03:19:33.465364', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO smp.smp_audit VALUES (123, '2027-01-01 03:19:34.962491', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (124, '2027-01-01 03:19:34.970926', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (125, '2027-01-01 03:19:34.973713', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (126, '2027-01-01 03:19:34.977746', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (127, '2027-01-01 03:19:43.604246', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO smp.smp_audit VALUES (128, '2027-01-01 03:19:44.948618', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (129, '2027-01-01 03:19:44.954954', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (130, '2027-01-01 03:19:44.959213', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (131, '2027-01-01 03:19:44.965278', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (132, '2027-01-01 03:19:54.777215', '$GUEST$', 'execute', true, '{"audit-initialized":[]}');
INSERT INTO smp.smp_audit VALUES (133, '2027-01-01 03:19:56.180549', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (134, '2027-01-01 03:19:56.186846', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugadmin","writablerestapi","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (135, '2027-01-01 03:19:56.191516', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugconfig","config","already-assigned"]}');
INSERT INTO smp.smp_audit VALUES (136, '2027-01-01 03:19:56.196913', '$GUEST$', 'modify', false, '{"usergroup":["assign-role","ugwritablerestapi","writablerestapi","already-assigned"]}');

INSERT INTO smp.smp_bce VALUES ('id20', 'iso6523-actorid-upis::9915:takeover-a', NULL, 'CZ', 'Jihlava', '[{"id":"id21","scheme":"VAT","value":"CZ12345678"}]', '["https://example.org"]', '[{"id":"id22","type":"support","name":"Jana","phone":"+420 1","email":"jana@example.org"}]', 'Poznámka', '2024-02-29', '[{"name":"Převzatá firma s.r.o.","language":"cs"},{"name":"Taken over Ltd.","language":"en"}]');

INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/as4', '2', true, '2026-01-15 08:30:00', 'Účetní služba & příjem', '2029-08-01 00:00:00', 'https://example.org/contact', 'https://example.org/info', 'peppol-transport-as4-v2_0', '[{"Any":"<End xmlns=\"urn:example:ext\"><Value a=\"1\">End ž</Value></End>"}]', 'id0');
INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/cef', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'bdxr-transport-ebms3-as4-v1p0', NULL, 'id1');
INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/second', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id2');
INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/main', NULL, false, '2026-10-25 02:30:00', 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id3');
INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/orders', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id4');
INSERT INTO smp.smp_endpoint VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', 'MIIDUzCCAjugAwIBAgIUC8G+OHcB5LZwVu6iXzFJLjT/VXEwDQYJKoZIhvcNAQELBQAwOTESMBAGA1UEAwwJUFNNMDAwMDAxMRYwFAYDVQQKDA1YZW5hLlNtcCB0ZXN0MQswCQYDVQQGEwJDWjAeFw0yNzAxMDEwMjE0NTRaFw00NjEyMjcwMjE0NTRaMDkxEjAQBgNVBAMMCVBTTTAwMDAwMTEWMBQGA1UECgwNWGVuYS5TbXAgdGVzdDELMAkGA1UEBhMCQ1owggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQC+p8QNC0e0nEpvcqGNRKduXwtBX7RUz1pkG/z0ldIDtrdK9qN92PYI6g701g1KP1L3Iz6KwwSnmQlBvyewm3CeEVC9Oj8pN0Jzz79Vq0lVuKlV4nrfgojiB7i7T6Zdo0pgrNqOdEvuSNCypv31TCTwaBn+wMEjn3JHlrS4+F7BPIvaZgh3mGdZBcsLnCqW3G7fS3UbeHdfKGi/5lz2uu0NdOZzHlXZr/0jOJdYIBYHwpnQpI7cebHjOqeG4JnIpQClcdV/q1LItbH1emwZJ+SiwMNYy5pJTy4r1IVxPuzaUtnTdwo3mX/zbfuKIxXEzsTw9bxsBBsDp+BEfgjo4lNZAgMBAAGjUzBRMB0GA1UdDgQWBBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAfBgNVHSMEGDAWgBSKMgTiJs5T+zy8qvdqbCw9z3y2BDAPBgNVHRMBAf8EBTADAQH/MA0GCSqGSIb3DQEBCwUAA4IBAQBAIK6Z8XPDTRPTHQkuvBx67FV+6g5S2RKh+TKKFJmfXaTGW+gjUsbMO42Fw2hL1CEVIoHMBoskGg9QNmTwCy5Jrh8eyA0/MZzN4bZGsU50zBoyMtMpKE1I0Gfdl3rDgwm7KkTDU3N9T26ZJF3M7Uzqs1sF9F67mPROtv3xJ1pCXRxfZoYJyWq0fHm6oXh3ShmPBzj6kkWA1PoNcUL8ulnNef02HLk+ITVujRb//w8eGPuV/qKeZfbVP+W7VfkhGrlnMB5StL6fFW33P27mCq0GlI1DRVuIrBGkICwkLPeRhBTS3GiRCGRcB7LAyCFBIIX20NRL+jZh8hO3kAfMKzit', 'https://ap.example.org/c', NULL, false, NULL, 'Účetní služba & příjem', NULL, 'https://example.org/contact', NULL, 'peppol-transport-as4-v2_0', NULL, 'id23');

INSERT INTO smp.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'admin');
INSERT INTO smp.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'admin');
INSERT INTO smp.smp_ownership VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'id6');

INSERT INTO smp.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', '[{"Any":"<Process xmlns=\"urn:example:ext\"><Value a=\"1\">Process ž</Value></Process>"}]');
INSERT INTO smp.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);
INSERT INTO smp.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0', NULL);
INSERT INTO smp.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);
INSERT INTO smp.smp_process VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', 'cenbii-procid-ubl', 'urn:fdc:peppol.eu:poacc:bis:order_only:3', NULL);

INSERT INTO smp.smp_secrole VALUES ('config', '2027-01-01 03:15:35.924347', NULL, NULL, NULL, NULL, NULL, NULL, 'Config user', NULL);
INSERT INTO smp.smp_secrole VALUES ('writablerestapi', '2027-01-01 03:15:35.930827', NULL, NULL, NULL, NULL, NULL, NULL, 'Writable REST API access', NULL);

INSERT INTO smp.smp_sectotp VALUES ('id5', 'TM5L4RHYEJFFVV6V7FOR6JE5Y2RCOC7K', true, '2027-01-01 03:17:47.850114', 59958995, '092d719f823e21408096558e0e5f8ea597e1dc25e4a2f88a971639a712c17c5e6499c5f12b7c6977e438dd1d36ddd32fbd35c2daaf15bcd80c7db614bac1e85a
d16166cac8a5d251434e3f169bb19ea7eb79c3543fd13255cf097a52aa26b3bd00fb7891a1bb6a9b426b7e86b315da72dcfa42bd1fc9b9673d006b8e700e25d1
a1d43ec80a61a0b0a3400f4bc74bde278b283eefed1ca716f6a6b07a200205d25527230055210306e04a276a76f2c16ed6ba94019b485eec0a0a38b3181f195e
1366f8536b29909e88cfc7da14ef72089bc51f22b30fdee8dfcc5dd0c3c72f8b534559a2f0577a1829d0c5af1a694f573ab9c16de352b639423a913116aba1de
ea2d748cf84a23b77ea62b59e02179a047758320ed4e667812d34f3ec3869758d8721c1c02f74d8e4781f9a61a6473bcd021c286945e05833cef0c8401c10f31
c60e1ff4b2f5271de7b0ac9dbc43387708d2aae0a65bc3b6c30ebc55fe5af02401de52c6b94994c4b016cfbb3fdad411ae931ea679e5d94ad08db03661599a72
3601b194e6ccd8f8904c25bf34f42072ef80d488b61ce029a774ef1ab4830e820e02b72193e96c7bee4221fbae490a87e1b9d4e6a6fc88e5da7380581dc1c737
7a94231a37577a49bff7a6f9fc700a34deac3dbaf00829ee908bd239a8b1b34b5583caae270d518e836d60ab260d6cbe0fc5e1f3056226c9b2894bf9cfb1c1fb
74b41ea0abc8edf7b3d4715aa068f0594944ac430f19a08e84aa760050cef21d02f8be90b44c9c4d00e34ee47900db6086ab9fc67cf4a92a8ba67148527e6277
36ee4a34d537e0abb4edcb558799d1b9d4aea5e964d9e227e6b04d7705dbd0fce110dd9cb9ad88757b6d962cf0d62be100258e5109845cc522e574accd90cfb0');

INSERT INTO smp.smp_secuser VALUES ('id6', '2027-01-01 03:17:03.591394', 'admin', NULL, NULL, NULL, NULL, NULL, 'petr@example.org', 'petr@example.org', 'PBKDF2_SHA256_100000_48', '144e3523a40631580692388924aef42a5beaae660e48e3176f68c72cff13f4b9', 'ef0f9ca6573c24ab361c8784726973e3d397cd73683b0f2ac3c6a9533a5c72a8a73bd5a240d522a08ff646a68115e137', 'Petr', 'Svoboda', '', 'en_US', NULL, 0, 0, false);
INSERT INTO smp.smp_secuser VALUES ('id5', '2027-01-01 03:17:02.251102', 'admin', NULL, NULL, NULL, NULL, NULL, 'jana@example.org', 'jana@example.org', 'PBKDF2_SHA256_100000_48', '631bc2c991a28912e759e8e12f26ca9e914789014786697c72136ccffcb3c287', 'fd7d44f6b810fec98b6e87c0ce054f09a1d54cfd1993601541e770415d5c9d42769e86610e79674dd8e1434f9c42c2e2', 'Jana', 'Nováková', '', 'en_US', '2027-01-01 03:17:46.629149', 3, 0, false);
INSERT INTO smp.smp_secuser VALUES ('id7', '2027-01-01 03:17:04.934839', 'admin', NULL, NULL, '2027-01-01 03:18:21.352246', 'admin', NULL, 'old@example.org', 'old@example.org', 'PBKDF2_SHA256_100000_48', 'ba3e41c572d32411bd2e0a6449088d4785e2f74b50a177431797769ced3fa6de', '4545585da62fddcf13e8292b8926b9e15422bf069282136bcb25f1b48666fc321adf93a25960a11b2ed3b102c443f18f', 'Old', 'User', '', 'en_US', NULL, 0, 0, false);
INSERT INTO smp.smp_secuser VALUES ('admin', '2027-01-01 03:15:35.918711', NULL, NULL, NULL, NULL, NULL, NULL, 'admin@helger.com', 'admin@helger.com', 'PBKDF2_SHA256_100000_48', '20f471f8e3be1e9fce3518258144b27305161100d8811353255a4e8fbe92fc17', 'bb4f47ce47ed0d9dffcb02d9297b5c6e5d751afc1f6030a46ad763c40e751ea8b43e3c1ad6f552b1ad614a3a502fc367', NULL, 'Administrator', NULL, 'en_US', '2027-01-01 03:19:23.130431', 9, 0, false);

INSERT INTO smp.smp_secusergroup VALUES ('ugadmin', '2027-01-01 03:15:35.934275', NULL, '2027-01-01 03:17:02.253969', 'admin', NULL, NULL, NULL, 'Administrators', NULL, '["admin","id5"]', '["writablerestapi","config"]');
INSERT INTO smp.smp_secusergroup VALUES ('ugwritablerestapi', '2027-01-01 03:15:35.960488', NULL, '2027-01-01 03:17:03.595127', 'admin', NULL, NULL, NULL, 'Writable REST API users', NULL, '["id6"]', '["writablerestapi"]');
INSERT INTO smp.smp_secusergroup VALUES ('ugconfig', '2027-01-01 03:15:35.953179', NULL, '2027-01-01 03:17:04.939011', 'admin', NULL, NULL, NULL, 'Config user', NULL, '["id7"]', '["config"]');

INSERT INTO smp.smp_secusertoken VALUES ('id8', '2027-01-01 03:17:06.218884', 'admin', NULL, NULL, NULL, NULL, NULL, '[{"token":"takeover-token-of-petr-0123456789","notbefore":"2027-01-01T03:17:06.218958257","revocation":{"revoked":false}}]', 'id6', NULL);

INSERT INTO smp.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-b', NULL, NULL);
INSERT INTO smp.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-a', '<Group xmlns="urn:example:ext"><Value a="1">Group ž</Value></Group>', '[{"type":"public","name":"region","value":"Vysočina"}]');
INSERT INTO smp.smp_service_group VALUES ('iso6523-actorid-upis', '9915:takeover-c', NULL, NULL);

INSERT INTO smp.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', '[{"Any":"<Info xmlns=\"urn:example:ext\"><Value a=\"1\">Info ž</Value></Info>"}]');
INSERT INTO smp.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', NULL);
INSERT INTO smp.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-b', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', NULL);
INSERT INTO smp.smp_service_metadata VALUES ('iso6523-actorid-upis', '9915:takeover-c', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:Order-2::Order##urn:fdc:peppol.eu:poacc:trns:order:3::2.1', NULL);

INSERT INTO smp.smp_service_metadata_red VALUES ('iso6523-actorid-upis', '9915:takeover-a', 'busdox-docid-qns', 'urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2::CreditNote##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1', 'CN=PSM000002,O=Other,C=CZ', 'https://smp2.example.org/iso6523-actorid-upis%3A%3A9915%3Atakeover-a/services/busdox-docid-qns%3A%3Aurn%3Aoasis%3Anames%3Aspecification%3Aubl%3Aschema%3Axsd%3ACreditNote-2%3A%3ACreditNote%23%23urn%3Acen.eu%3Aen16931%3A2017%23compliant%23urn%3Afdc%3Apeppol.eu%3A2017%3Apoacc%3Abilling%3A3.0%3A%3A2.1', NULL, NULL);

INSERT INTO smp.smp_settings VALUES ('latest-id', '40');
INSERT INTO smp.smp_settings VALUES ('smp-rest-writable-api-disabled', 'false');
INSERT INTO smp.smp_settings VALUES ('directory-enabled', 'true');
INSERT INTO smp.smp_settings VALUES ('directory-required', 'false');
INSERT INTO smp.smp_settings VALUES ('directory-auto-update', 'false');
INSERT INTO smp.smp_settings VALUES ('directory-hostname', 'http://127.0.0.1:9');
INSERT INTO smp.smp_settings VALUES ('sml-enabled', 'false');
INSERT INTO smp.smp_settings VALUES ('sml-required', 'true');
INSERT INTO smp.smp_settings VALUES ('smlinfo-id', NULL);

INSERT INTO smp.smp_sys_message VALUES ('e', '2027-01-01 03:19:09.736753', 'Údržba v sobotu');

INSERT INTO smp.smp_sys_migration VALUES ('ensure-transport-profiles-128', '2027-01-01 03:15:35.572563', true, NULL);

SELECT pg_catalog.setval('smp.smp_audit_id_seq', 136, true);

ALTER TABLE ONLY smp.flyway_schema_history
    ADD CONSTRAINT flyway_schema_history_pk PRIMARY KEY (installed_rank);

ALTER TABLE ONLY smp.smp_audit
    ADD CONSTRAINT smp_audit_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_bce
    ADD CONSTRAINT smp_bce_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_endpoint
    ADD CONSTRAINT smp_endpoint_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_long_running_job
    ADD CONSTRAINT smp_long_running_job_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_ownership
    ADD CONSTRAINT smp_ownership_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, username);

ALTER TABLE ONLY smp.smp_pmigration
    ADD CONSTRAINT smp_pmigration_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_process
    ADD CONSTRAINT smp_process_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier);

ALTER TABLE ONLY smp.smp_secrole
    ADD CONSTRAINT smp_secrole_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_sectotp
    ADD CONSTRAINT smp_sectotp_pkey PRIMARY KEY (userid);

ALTER TABLE ONLY smp.smp_secuser
    ADD CONSTRAINT smp_secuser_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_secusergroup
    ADD CONSTRAINT smp_secusergroup_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_secusertoken
    ADD CONSTRAINT smp_secusertoken_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_service_group
    ADD CONSTRAINT smp_service_group_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier);

ALTER TABLE ONLY smp.smp_service_metadata
    ADD CONSTRAINT smp_service_metadata_pkey PRIMARY KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier);

ALTER TABLE ONLY smp.smp_service_metadata_red
    ADD CONSTRAINT smp_service_metadata_redirection_pkey PRIMARY KEY (documentidentifierscheme, businessidentifier, businessidentifierscheme, documentidentifier);

ALTER TABLE ONLY smp.smp_settings
    ADD CONSTRAINT smp_settings_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_sml_info
    ADD CONSTRAINT smp_sml_info_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.smp_tprofile
    ADD CONSTRAINT smp_tprofile_pkey PRIMARY KEY (id);

ALTER TABLE ONLY smp.tomcat_sessions
    ADD CONSTRAINT tomcat_sessions_pkey PRIMARY KEY (session_id);

CREATE INDEX flyway_schema_history_s_idx ON smp.flyway_schema_history USING btree (success);

CREATE INDEX idx_app_name ON smp.tomcat_sessions USING btree (app_name);

CREATE INDEX idx_smp_sys_migration_mid ON smp.smp_sys_migration USING btree (migration_id);

CREATE INDEX ix_smp_audit_dt ON smp.smp_audit USING btree (dt);

CREATE INDEX ix_smp_audit_userid ON smp.smp_audit USING btree (userid);

CREATE INDEX ix_smp_bce_pid ON smp.smp_bce USING btree (pid);

CREATE INDEX ix_smp_endpoint_process ON smp.smp_endpoint USING btree (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier);

CREATE INDEX ix_smp_endpoint_tprofile ON smp.smp_endpoint USING btree (transportprofile);

CREATE INDEX ix_smp_long_running_job_jt ON smp.smp_long_running_job USING btree (job_type);

CREATE INDEX ix_smp_ownership_username ON smp.smp_ownership USING btree (username);

CREATE INDEX ix_smp_pmigration_dir_state ON smp.smp_pmigration USING btree (direction, state);

CREATE INDEX ix_smp_pmigration_pid ON smp.smp_pmigration USING btree (pid);

CREATE INDEX ix_smp_secuser_email ON smp.smp_secuser USING btree (email);

CREATE INDEX ix_smp_secuser_loginname ON smp.smp_secuser USING btree (loginname);

CREATE INDEX ix_smp_secusertoken_userid ON smp.smp_secusertoken USING btree (userid);

CREATE INDEX ix_smp_smr_participant ON smp.smp_service_metadata_red USING btree (businessidentifierscheme, businessidentifier);

ALTER TABLE ONLY smp.smp_endpoint
    ADD CONSTRAINT fk_smp_endpoint_documentidentifierscheme FOREIGN KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier) REFERENCES smp.smp_process(businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier, processidentifiertype, processidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY smp.smp_ownership
    ADD CONSTRAINT fk_smp_ownership_id FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES smp.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY smp.smp_process
    ADD CONSTRAINT fk_smp_process_documentidentifierscheme FOREIGN KEY (businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier) REFERENCES smp.smp_service_metadata(businessidentifierscheme, businessidentifier, documentidentifierscheme, documentidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY smp.smp_service_metadata_red
    ADD CONSTRAINT fk_smp_redirect_businessidentifier FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES smp.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY smp.smp_service_metadata
    ADD CONSTRAINT fk_smp_service_metadata_businessidentifier FOREIGN KEY (businessidentifierscheme, businessidentifier) REFERENCES smp.smp_service_group(businessidentifierscheme, businessidentifier) ON UPDATE CASCADE ON DELETE CASCADE;
