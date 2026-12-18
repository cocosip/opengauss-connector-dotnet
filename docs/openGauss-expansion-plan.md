# openGauss 驱动扩展与发布方案

更新时间：2026-12-18。现状基线见 [opengauss-connector-progress.md](opengauss-connector-progress.md)，部署基线见 `D:\db-install\openGauss-172.16.2.101-部署与账号手册.md`（v1.1）。

本方案把缺口分为三类：**现有实例上可完成的验证/配置调整**、**需要新增独立部署的验证环境**、**需要新协议或原生 TLS 代码的独立开发项目**。当前 7.0.0 单机实例保持为 PG/A/B 主验证环境，不把集群/升级/TLCP 等重配置叠加到它上面。

**执行范围更新（用户 2026-12-18 决定）**：当前只执行第一阶段；6.0.6 暂不部署，ATF/oGRAC/TLCP 暂不做。标准 TLS 已经是现有实例的能力（`ssl=on`、TLSv1.3，手册已记录），第一阶段不重复部署或开发 TLS；C05 只补验证客户端证书的 mTLS（`cert` HBA），与已有服务端 TLS 区分。

## 0. 发布门槛

- `0.1.0` 预览版门槛：build 无警告错误；离线测试通过；7 个包及其消费测试通过；PG `appdb` net10 全量 live 通过；新增能力在支持矩阵范围内有 live 测试；已知限制写入 release notes。
- 正式“全兼容”版本门槛：另行达到 PG/A/B 支持矩阵的全部承诺项；6.0.6 独立矩阵通过；ATF/oGRAC/TLCP 等只有在实现并通过各自环境验收后才写入承诺范围。环境阻塞项不能冒充通过。

## 1. 现有 7.0.0 实例上就能做：不需要重新部署

### A1. C04 cleartext 认证（当前 openGauss 7.0.0 无法按 HBA 验收）

已核对 openGauss 7.0.0 的 `auth.cpp` HBA 方法：支持 `md5/sha256/sm3/trust/cert/gss/sspi/pam/ldap/ident/peer/krb5/IAM/reject`，**没有 `password`/cleartext 方法**。因此不能像 PostgreSQL 那样通过临时 HBA 规则验证驱动 `AuthenticationCleartextPassword` 路径；只能：

1. 把该路径标记为“驱动有上游代码、openGauss 7.0.0 服务端不提供此 HBA 方法，无法在现有实例 live 验收”；
2. 如需真正验收，另起标准 PostgreSQL 实例（不是 openGauss 6.0.6）；这不在第一阶段范围内。

### A2. C05 mTLS（配置级，复用现有 CA）

标准 TLS 已验证（`ssl=on`、TLSv1.3、可信根 `VerifyCA/VerifyFull` 通过），这里只做需要客户端证书的 mTLS 认证，不需要重新部署或重做服务端 TLS。

**状态（2026-12-18）**：已在现有实例 live 验证通过。临时生成 CN=`c05_mtls` 客户端证书/PKCS#12，添加 `hostssl appdb c05_mtls 172.16.0.0/16 cert`，以 `VerifyFull + RootCertificate + 客户端证书` 登录成功；不带证书报 `28000 connection requires a valid client certificate`。临时用户/证书/HBA 已全部清理并恢复，操作记录见部署手册 v1.1。

1. 以 `omm` 复制现有 `ca.crt/ca.key`（保留原文件），生成客户端证书 `client.crt/client.key`，CN 设为临时测试角色名；按驱动支持的客户端证书格式生成 PKCS#12 供 .NET 使用。
2. 备份 HBA，添加用户级 `cert` 规则（仅测试用户、仅测试库）；执行 reload/重启。
3. 用带客户端证书的 OpenGaussConnection 做连接测试，同时验证不带证书时被拒绝。
4. 恢复 HBA、删除临时证书/用户，记录到部署手册。

验收：带证书且 CA 校验通过时登录成功；无证书/错误证书被拒绝；可信根 `VerifyCA/VerifyFull` 现有测试仍通过。**不需要重装数据库**；需要先核对驱动客户端证书属性和 openGauss `cert` HBA 语法。

### A3. E11 逻辑复制基础验证（配置级，先补能力确认）

1. 当前 `wal_level=logical` 已开；确认 `max_wal_senders`（当前 4）是否足够本次测试，必要时用 `gs_guc` 调到 8 并重启。
2. 创建复制角色/发布表，建立逻辑复制槽和订阅，做一次 insert/update 验证与清理。
3. 若驱动复制 API 尚不支持逻辑复制流，补一个最小 live 测试或明确记录为未实现，不把“wal_level=logical”当作复制已通过。

验收：槽创建/读取/清理成功，复制记录到达目标；若只验证了配置，必须在文档中区分“配置就绪”和“复制 API 通过”。

**状态（2026-12-18）**：部分完成，需区分：

- 已通过：临时授予 `appuser` REPLICATION、`host replication` HBA、`max_wal_senders=50` 后，新增测试 `OpenGaussLogicalReplicationSmokeTests.PgOutput_slot_can_be_created` 用 `LogicalReplicationConnection.CreatePgOutputReplicationSlot` 创建 `pgoutput` 逻辑槽、查询 `pg_replication_slots` 校验并清理成功（net10）。
- 未通过：`StartReplication` 流式读取。在 `enable_thread_pool=off`、5432 端口下，openGauss 已发送 `CopyBothResponse`（抓取原始包为 `W 00 00 00 07 00 00 00`），但随后驱动读到的后端消息码不是已知 BackendMessageCode（多次诊断观测到 7/165/142/36/76 等），报 `Unknown message code`；把 CopyData 强制走慢路径后仍在后续读取出错（76），把全部消息临时走慢路径的诊断未完成（槽位仍 active，未验证 InsertMessage），所以尚未定位到协议差异根因，不能声称流式复制可用。保持 `enable_thread_pool=on` 时服务端要求复制连接走 HA 端口（实测 5433），驱动连接该端口在认证阶段被关闭（`EndOfStreamException`）。因此不能把槽创建成功当作逻辑复制流式验证通过。
- 前置差异：`enable_subscription=off` 时 openGauss 拒绝 `CREATE PUBLICATION`（`0A000 When enable_subscription is off, publication is disabled`）；测试期间临时设为 on，完成后恢复。
- 恢复状态：HBA 从 `/tmp/pg_hba.conf.c11.bak` 恢复，`appuser` NOREPLICATION，`enable_subscription=off`、`max_wal_senders=4`、`enable_thread_pool=on`，实例已重启并核对。

### A4. CI 中运行 live 测试（改仓库工作流，不需要改当前数据库）

现有 `.github/workflows/ci-cd.yml` 明确不包含需要服务的测试。增加独立 job，不污染普通 PR 的离线流水线：

- **方案 A（推荐，先做）**：将当前实例接入一个专用 GitHub Actions self-hosted runner，只在 `workflow_dispatch` 和 nightly `schedule` 运行。把 `OPENGAUSS_TEST_DB`、CA 材料放进 GitHub secrets，不写进日志；job 运行 `./eng/Test-Live.ps1 -Configuration Release`，先跑 `appdb` net10，再逐步扩到 net8/net9 和 `appdb_a`。
- **方案 B（隔离更好）**：workflow 启动专用 openGauss 7.0.0 容器/VM（不要与当前共享实例混用），等待端口 ready，初始化 `appdb`/`appdb_a`/`appdb_b`、测试角色/CA，再设置矩阵 DB/模式运行 live 测试；结束后销毁。容器镜像/启动命令需在目标 runner 上先验证。

**状态（2026-12-18）**：已新增 `.github/workflows/live-tests.yml`，只在 `schedule`（每日 18:00 UTC）和 `workflow_dispatch` 运行；job 需要带 `openGauss` 标签的 self-hosted runner，使用 `OPENGAUSS_TEST_DB`（必需）、`OPENGAUSS_TEST_DB_A`（可选）和 `OPENGAUSS_TEST_CA`（可选）secrets，运行 `appdb`/`appdb_a` net10 核心 live 测试并上传 TRX。仓库尚未配置 runner/secrets，因此该 workflow 还未在 GitHub 上实际执行；YAML 语法已通过本地解析。

验收：CI 失败时能保留 TRX；普通 PR 不因无可达数据库失败；nightly 产生 PG/A（及 B 专用集）结果并上传 artifact。**此项需要仓库 workflow 改动和 runner/secrets，不是数据库重部署。**

### A5. 最终回归矩阵（现有三库）

按顺序执行并记录 TRX：

1. `appdb` 全量 net10（当前基准 `3010 passed / 325 skipped / 0 failed`）；
2. `appdb_a` 全量 net10，再补 net8/net9；
3. B 模式按支持矩阵跑：T05 类型、ProcedureTests、FetchSizeTests 等专项，不要求 PG 全量通过；
4. `./eng/Test-Offline.ps1 -Configuration Release`、`./eng/Verify-Packages.ps1 -Configuration Release`、`./eng/Verify-UpstreamFidelity.ps1`；
5. 对间歇性 `PoolTests.ConnectionLifetime` 增加重跑记录或修成稳定测试，避免发布记录里出现未知失败。

**状态（2026-12-18）**：

- `appdb` net8/net9/net10 已跑完：net8/net10 全绿（3010 passed / 326 skipped）；net9 有 1 个 `CommandTests.Cancel_async_soft` 时序 flake，单独重跑通过（报告为 3009 passed / 326 skipped / 1 flake）。
- `appdb_a` 初跑三个 TFM 均为 3006 passed / 326 skipped / 4 failed，全部是 `JsonPathTests` 的 A 方言 quoted-member `'$."varname"'` 被服务端以 22P02 拒绝。已改为仅 A 模式跳过该带引号成员用例，保留 `'$'` 用例并在 PG 模式继续执行全部 8 条；net10 A 全量复跑通过（3006 passed / 330 skipped / 0 failed），PG JsonPath 8/8 通过；net8/net9 A 尚未在修正后重跑（之前失败项与 net10 相同）。偏差记录 D33。
- B 专项 net10 通过 12 passed / 3 skipped。
- 当前仍待完成：E11 流式复制协议兼容性（槽创建已通过）、GitHub runner/secrets 实际触发 workflow、C04 cleartext 只能标为 openGauss HBA 不支持而非通过。

## 2. 需要新增/重做部署的环境

### B1. openGauss 6.0.6 LTS 版本矩阵

- **方式**：新增一台独立 VM/容器或独立数据目录的第二实例（建议独立 VM，不打断当前实例；若同机必须使用不同端口/数据目录并有足够内存）。当前 7.4GB 机器已被多数据库占用，建议先停用非必要库或换机器。
- **步骤**：下载并校验官方 6.0.6 极简版包 -> 创建 `omm`/安装目录 -> `install.sh` 初始化（例：端口 5433）-> 建 `appdb`/`appdb_a`/`appdb_b`（6.0.6 支持的兼容模式）-> 建 `ogadmin`/`appuser`、设置 schema `gaussdb` 与 `search_path` -> 配标准 TLS -> 跑冒烟和 live 套件 -> 更新部署手册/矩阵报告。
- **验收**：`select version()` 为 6.0.6；PG/A 全量 live 结果、B 专用子集结果、包/offline 结果分列记录；不得用 7.0.0 的结果替代。

### B2. C10 ATF / CM 集群

- **部署**：新增至少 2 个节点（推荐 3 节点便于 CM 选主）或按 openGauss 7.0.0 企业版/OM 文档部署带 CM 的一主多备集群；使用 CM 管理主备切换，再部署官方 ATF 组件并配置 TLS 证书。
- **先验收数据库/官方 JDBC**：使用官方 JDBC 7.0.0 的 `enableATF=true`、`atfLevel=U`、`atfAddress`、`atfSslcert` 等参数确认主库故障时事务恢复可工作，保留 CM/ATF/数据库日志。
- **再实现 .NET 驱动**：这是独立开发项：连接参数解析（`enableATF`/`atfLevel`/`atfAddress`/`atfSslcert`/重连参数）、SQL 与快照缓存、故障时连接切换、恢复阶段重放事务和 GUC 恢复、幂等边界与取消/超时测试。不能只在驱动中加几个开关字符串。
- **验收**：在测试集群中 kill 主库，执行中的事务在备库恢复并提交，应用层无异常；记录 CM/ATF 版本、节点数、并发/故障用例和限制。

### B3. C11 oGRAC

- **部署**：按 oGRAC 官方文档另起服务（文档示例连接 `jdbc:oGRAC://host:port`，端口示例 8000），不要在现有 PostgreSQL 5432 上尝试改参数冒充。
- **驱动实现**：oGRAC 使用 ORStream/ORQueryExecutor/ORPackageHead 等独立协议，建议新建独立协议项目/程序集（例如 `OpenGaussConnector.OGrac`）或抽象 Transport 层，先完成握手、认证、简单查询和类型读取，再扩展参数、事务、批量；复用现有 ADO.NET 公共层但不改写 PG v3 主路径。
- **验收**：连 oGRAC 服务完成建表/参数查询/事务/类型读取，接口契约与现有驱动一致；不支持的协议能力明确列出。此项工作量和风险均高于在现有实例上补测试。

### B4. C12 TLCP / 国密 TLS

- **新服务端**：当前服务端是标准构建，不能把参数改成 TLCP。需另准备 **tassl 构建的 openGauss 7.0.0** 实例，按文档配置双证书（签名证书/私钥 + 加密证书/私钥）及 GM 密码套件（如 ECC-SM4-SM3/ECC-SM4-GCM-SM3），并先用官方 JDBC 或 gsql 验证 TLCP 握手成功。
- **驱动实现**：.NET SslStream 不支持 TLCP/SM2/SM3/SM4 套件；需要新增可选的原生 TLS 后端（例如基于 tassl/GmSSL 的 native library + P/Invoke），把现有物理连接流抽象成 `ITlsTransport`，保留标准 TLS 后端不动。实现证书加载（双证书）、协议协商、校验和错误映射。
- **验收**：TLCP 服务器上单/双向 GM 认证连接成功，`sslmode` 语义、错误证书拒绝、普通 TLS 回归均通过；记录 `tassl`/OS 依赖与打包约束。

### B5. E08 B 模式 refcursor

- 先在独立测试实例验证 openGauss 7.0.0 的 B/Dolphin 是否提供任何 `OPEN`/游标返回语法；若官方明确不支持，则**不做驱动伪造**，在支持矩阵写“B 模式 refcursor 不支持，建议用 A/PG 模式”。
- 若后续版本/补丁支持，先在官方 JDBC/gsql 建立最小可重复脚本，再在 .NET 驱动加 B 方言流程测试；当前证据是单查询过程体无 `OPEN` 语法，强制返回文本 `refcursor` 还导致读取异常，需避免再次污染主实例（在一次性实例验证）。

## 3. 其他 C04 认证变体

- **GSS**：在 Linux 测试环境部署 KDC（krb5-server/krb5-workstation），为数据库生成服务主体和 keytab，配置 `pg_hba.conf` 的 gss 规则，先用官方 gsql/JDBC 验证 Kerberos；再用 Linux 客户端跑 .NET GSS live 测试。Windows SSPI 需要 Windows 域环境，不能由当前 Linux 单机直接验收。
- **标准 PostgreSQL SCRAM**：openGauss 7.0.0 自定义认证码（auth code 10 的 custom SHA256/SM3）与 PostgreSQL SCRAM 不同；如目标是 PostgreSQL SCRAM，需要另起标准 PostgreSQL 实例验证现有 SASL 代码，不要把 openGauss 结果当 PostgreSQL SCRAM 结果。
- **cleartext** 按 A1 在现有实例临时验证后可恢复，不需要部署。

## 4. 建议执行顺序和产出

1. **本周/当前实例**：A1 C04 cleartext、A2 mTLS、A5 最终矩阵、A4 接入 CI（self-hosted nightly 先跑 PG net10，再扩 A/B 专项）。
2. **下一环境**：B1 6.0.6 独立实例，跑版本矩阵并更新部署手册。
3. **产品决策**：B5 B refcursor 查最新官方支持；C10/C11/C12 若进入正式承诺范围，分别立项 B2/B3/B4，不阻塞已有 7.0.0 PG/A/B 功能发布。
4. **发布策略**：先以 `0.1.0` 预览版发布支持矩阵内的能力；ATF/oGRAC/TLCP/6.0.6/复制升级等只有在各自环境验收并更新 release notes 后才扩大承诺范围。
