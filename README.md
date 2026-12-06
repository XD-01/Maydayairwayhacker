# Mayday Airways 赌场助手

面向《Mayday Airways》单机 / 自建房间（房主）的赌场小游戏辅助工具。一次性给游戏打补丁，之后双击 `MaydayCasino.exe` 即可启动游戏并加载叠加层菜单。

- HTTP 提示：仅用于本地单人游玩或自己开的房间，服务端就是你的进程，改动只影响你自己的存档与房间。
- 联机进入别人的房间时无效：结果、暗牌、雷区布局和钱包都由房主进程计算，客户端改不了。

## 支持内容

| 机台 | 能力 |
| --- | --- |
| Mines 扫雷 | 透视全部地雷位置、局中清空雷区（必赢）、剩余雷数 / 已开格 / 下一格倍率 |
| Blackjack 21 点 | 显示庄家暗牌与当前点数、是否 Blackjack |
| Slots 老虎机 | 三个转轮分别指定符号（杯 / 圆环 / 箱子 / 锤子 / 金币 / 飞机）、一键三同转 |
| Wheel 大转盘 | 指定 0~15 段位，界面直接显示该段倍率 |
| Roulette 轮盘 | 指定 0~36 号码强开；红 / 黑 / 单 / 双 / 大 / 小 一键押注并强开对应结果；清除强开 |
| Race 赛小鸡 | 指定 1~4 车道，押注与该道冠军一起下发 |
| Penguin 企鹅跳板 | 单步指定「下一步安全 / 下一步爆」，或持续每步安全 |
| 钱包 | 加一千 / 一万 / 十万 / 百万，或输入任意金额直接设为（房主写 SyncVar，全房间同步）；「锁钱」开关会维持保底金额，读档或当日重开后自动补回 |

下注额可调（100 ~ 1000 万，×10 步进），每次操作前自动把注额下发给机台，所以赔率按你设的注额结算。

## 使用

1. 把 `MaydayCasino.exe` 放到游戏根目录（与 `MaydayAirways.exe` 同级）。
2. 完全退出游戏后双击运行，工具会自动备份并打补丁，然后启动游戏。
3. 进入赌场，按 `Insert` 打开 / 关闭菜单。

快捷键（按住左 `Alt`）：

| 键 | 功能 |
| --- | --- |
| `Alt+1` | 透视开关 |
| `Alt+2` | 必赢开关（Mines 清空雷区） |
| `Alt+3` | 企鹅每步安全开关 |
| `Alt+4` / `Alt+5` / `Alt+6` | 加 1 千 / 1 万 / 100 万 |

菜单里「恢复」按钮会还原到原始 `Assembly-CSharp.dll`（备份文件为 `Assembly-CSharp.dll.orig`）。

## 钱被还原 / 提示钱不够

游戏每天开始时会把钱包做成「日初检查点」（`Mayday.Save.SaveRunner`，`core.run` 里的 `money`）。读档继续、当日失败重开都会把钱包**回滚到日初金额**，所以中途改的钱会在第二天消失，随后所有购买都提示 `not enough money`。

菜单里的「锁钱」就是针对这一点：打开后记住你的保底金额（写入 `PlayerPrefs`），每半秒检查一次，只要钱包低于保底就用游戏自己的 `ServerAddMoney(delta, "ledger.dev")` 补回来，跨读档、跨重开都有效。改钱会自动打开「锁钱」并把新金额记为保底；不需要时手动关掉即可。改钱与补钱都优先走游戏自己的 `ServerAddMoney`，账本与 `TotalEarned` 保持一致。

## 构建

需要 .NET SDK（可构建 `net48` / `net472` 目标）与 Windows 桌面环境。

```powershell
# 1. 生成中文字形图集（扫描 Payload.cs 里的中文串）
dotnet build casino_tool/labelgen/labelgen.csproj -c Release
casino_tool/labelgen/bin/Release/net48/labelgen.exe `
  casino_tool/payload/Payload.cs `
  casino_tool/artifact/labels.png `
  casino_tool/payload/Labels.g.cs

# 2. 构建叠加层载荷
dotnet build casino_tool/payload/CasinoOverlayPayload.csproj -c Release
Copy-Item casino_tool/payload/bin/Release/CasinoOverlayPayload.dll casino_tool/artifact/ -Force

# 3. 构建注入器（把 Mono.Cecil 与载荷嵌进单文件 exe）
dotnet build casino_tool/patcher/MaydayCasino.csproj -c Release

# 4. 部署到游戏根目录
Copy-Item casino_tool/patcher/bin/Release/net48/MaydayCasino.exe . -Force
```

`MaydayCasino.exe` 也支持命令行：

```powershell
MaydayCasino.exe -install    # 只注入，不启动
MaydayCasino.exe -restore    # 还原原版
MaydayCasino.exe -launch     # 只启动游戏
MaydayCasino.exe -selftest   # 校验补丁 IL 是否正确
```

## 原理

1. 注入器用 Mono.Cecil 在 `Mayday.CoreBoot.Boot`（`[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`）方法体开头插入一段 `try { Assembly.LoadFrom(...) } catch {}`，把 `CasinoOverlay\CasinoOverlayPayload.dll` 加载进来。
2. 载荷订阅 `SceneManager.sceneLoaded` / `activeSceneChanged`，在场景加载后创建常驻 GameObject，挂上 IMGUI 叠加层。
3. 叠加层全部走反射，不引用游戏程序集：
   - 钱包：优先调用 `GameState.ServerAddMoney(delta, "ledger.dev")`（与游戏自带 DevMoney 同一条路径），失败时才回退到写 `NetworkMoney`（SyncVar setter，仅房主可写，写完全房间同步）；金额夹在 0 ~ 10 亿，避免溢出。
   - 机台操作：调用各机台自带的 `DevCommand(string[] args, PlayerNet who)` 开发者指令（`amount` / `spin` / `chip` / `race` / `force` 等）。
   - 透视：读 `CasinoMines.serverLayout` 位掩码与 `tiles` 的屏幕坐标；`CasinoMinesRules.MultText` 取下一格倍率。
   - 暗牌：读 `CasinoBlackjack.holeRank` 与 `round.dCards`，按 21 点规则算总点数。
   - 企鹅：直接写 `CasinoPenguin.forcedNext`（0 安全 / 1 爆）。
4. Unity 6 已删除 `Font.CreateDynamicFontFromOSFont` 且 `GUIStyle.font` 只读，中文因此改为构建期用系统字体渲染成 PNG 图集，运行时按字形矩形裁剪绘制（整串优先、单字回退，动态拼接的中文也能显示）。

## 目录

```
casino_tool/
  payload/   叠加层源码（菜单、ESP、反射封装、字形绘制）
  labelgen/  中文字形图集生成器
  patcher/   注入器（Mono.Cecil 打补丁 + 单文件打包）
  artifact/  构建中间产物（图集、载荷）
```

## 说明

- 只在游戏版本 `1.0.2`（Unity 6000.3.26f1，Mono 后端）上验证过；游戏更新后类名 / 字段名可能变化，需要重新对齐。
- 补丁只改 `MaydayAirways_Data/Managed/Assembly-CSharp.dll` 一个方法开头，其余逻辑与原版一致；`-restore` 可完全还原。
- 请自行承担使用风险，不要用于他人房间或任何在线对局。
