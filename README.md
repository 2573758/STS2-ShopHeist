# 商店大劫案 / Shop Heist（《杀戮尖塔 2》联机 Mod）

一个专为 **《杀戮尖塔 2》单人 & 多人联机（Co-op）** 设计的商店偷窃与抢劫 Mod，**100% 复用游戏本体原生 UI**（原生确认弹窗 `NVerticalPopup`、原生气泡 `NMerchantDialogue` / `NSpeechBubbleVfx`、原生悬浮提示 `HoverTip`），零额外贴图包（`has_pck: false`）。

> 前置依赖：**[STS2-RitsuLib](https://github.com/BAKAOLC/STS2-RitsuLib)**（Steam 创意工坊 ID：`3747602295`）。联机时请确保所有玩家安装相同版本。

---

## 核心玩法

### 1. 掷骰子偷取（先罚款警告，再全队开打）
- 打开商店货架后，**鼠标悬停**在卡牌、遗物或药水上即可在原版提示框中看到当前偷窃成功率与罚款规则。
- **右键点击商品**弹出游戏原生确认窗（按住 `Shift + 右键` 可保留原版商品预览）：
  - **基础成功率按稀有度区分**（均可在游戏内 RitsuLib 模组设置中自由调整）：
    - 药水：普通 75% / 罕见 60% / 稀有 40%
    - 卡牌：普通 70% / 罕见 50% / 稀有 35%
    - 遗物：普通 50% / 罕见 35% / 稀有与商店专属 20%
  - **连偷递减**：每在同一家店偷成功 1 次，全队后续在该店偷窃的成功率 `-15%`（最低保底 5%）。
  - **确定性联机骰子**：全端使用确定性哈希掷 1~100 骰子，不消耗游戏原版 RNG，彻底避免联机不同步。
- **阶梯式失手惩罚**：
  1. **第 1 次失手（且金币足够交罚款）**：失手者被扣除一笔罚款（默认商品原价 50%，最低 30 金），存入本店“没收金库”，商人冒出原版气泡警告全队，**不会立刻把队友拖进战斗**。
  2. **本店累计第 2 次失手**（不论是另一名队友失手，还是本人再犯），或**失手者金币不够交罚款**：商人彻底翻脸，**全队同步进入商人战斗**！
- **偷窃战胜利结算（B 方案）**：
  - 本店被商人没收的全部罚款按玩家自动生成原版 **返还金币奖励（`GoldReward`）**；
  - 触发战斗的那件**遗物 / 卡牌 / 药水**一并放入窃贼的**原版战斗奖励界面**；
  - 领完奖励点击继续后**直接离开本商店节点**（回到大地图），且**本层后续商店照常营业**。

### 2. 频繁点击商人直接抢劫（联机投票 + 本层禁商）
- 在商店房间内**频繁右键戳商人**（或反复点击打开商人）达到 5 次：
  - 前 4 次每次由商人弹出原版气泡警告；
  - 第 5 次弹出与游戏本体一致的原生确认窗 **“抢劫商人？”**。
- **联机投票机制**：
  - 单人模式确认后直接开打；
  - 多人联机时，确认后向全体队友弹出原生投票窗，**全员同意后同步开战**，任一人取消则和平散场。
- **直接抢劫胜利结算**：
  - 战后返回**同一家商店**（全队各自货架原样保留），**所有商品变为 0 金**（同时禁用快递员 `TheCourier` 补货防无限刷）；
  - **本层（当前 Act）**剩余的商店节点将不再出现商人，留空地毯与纸条气泡；**进入下一层（下一幕）后商人恢复营业**。

### 3. 战斗内机制扩展点（预留）
战斗内的自定义玩法已全部解耦到 [`Scripts/Combat/`](Scripts/Combat/)：
- `ShopCombatEncounterFactory.cs`：当前默认复用游戏原版商人遭遇战（`FakeMerchantEventEncounter`），可随时替换为自定义商人 Boss 数值、词条或区分偷窃/抢劫形态。
- `ShopCombatHooks.cs`：预留战斗启动与结束生命周期钩子，后续可无缝挂载“战斗中随时逃跑（含联机撤退投票与扣血/扣钱惩罚）”等机制。

---

## 本地编译与安装

### 前置环境
- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- 已安装《杀戮尖塔 2》**v0.115.0**（public-beta 0.115.0+）
- Steam 创意工坊已订阅并安装 **STS2-RitsuLib**（`3747602295`，`v0.6.26+`；注：RitsuLib 在 0.115.0 上官方加载 `compat/0.114.0` ABI 兼容基线，本工程 `.csproj` 已自动适配）
- 代码完全遵循 Mega Crit 0.115.0 创意工坊安全规范（纯托管 C#、无 `unsafe` / 无 P/Invoke / 无动态代码生成 / 无直接全局磁盘访问）

### 编译步骤
1. 克隆本仓库：
   ```bash
   git clone https://github.com/2573758/STS2-ShopHeist.git
   cd STS2-ShopHeist
   ```
2. （可选）如果游戏不在默认 Steam 目录，复制 `Directory.Build.props.example` 为 `Directory.Build.props`，填入你的 `Sts2Dir` 和 `RitsuLibDir`。
3. 执行编译（会自动将 `ShopHeist.dll` 和 `ShopHeist.json` 复制到 `<游戏目录>/mods/ShopHeist/`）：
   ```bash
   dotnet build -c Release
   ```
4. 启动游戏，在模组列表中启用 **商店大劫案 / Shop Heist** 与 **STS2-RitsuLib** 即可！

> 如果你在手机端或不方便本地装 .NET SDK，也可以在回到电脑后直接把游戏目录中的 `sts2.dll`、`GodotSharp.dll`、`0Harmony.dll`（及 RitsuLib DLL）发给 AI 在云端直接编译出成品包。

---

## 目录结构
```text
STS2-ShopHeist/
├── ShopHeist.csproj                 # .NET 9 + Godot.NET.Sdk/4.5.1 项目配置
├── ShopHeist.json                   # STS2 Mod Manifest（依赖 STS2-RitsuLib）
├── Directory.Build.props.example    # 本地游戏/RitsuLib 路径模板
└── Scripts/
    ├── Entry.cs                     # Mod 入口与初始化
    ├── Config/                      # 全局配置与 RitsuLib ModSettings 面板
    ├── Localization/                # 中英文文案与商人气泡台词
    ├── State/                       # 单局持久化（按层记录抢劫）与商店会话状态
    ├── Steal/                       # 概率计算、右键偷窃交互与确定性联机骰子动作
    ├── Rob/                         # 频繁戳商人检测与联机抢劫投票动作
    ├── Combat/                      # 商人战斗启动、战利品构建与战斗内玩法扩展点
    ├── UI/                          # 100% 复用原版弹窗 / 气泡 / 悬浮提示封装
    └── Patches/                     # Harmony 补丁（商店房间、槽位、价格、存档恢复）
```
