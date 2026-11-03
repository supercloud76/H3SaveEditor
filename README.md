# h3sed-cs

《英雄无敌3》存档编辑器 h3sed 的 C# (.NET) 移植，只做 Windows 版。

- src/H3sed.Core —— 存档解析、数据表、导出、翻译层
- src/H3sed.Cli —— 命令行工具
- src/H3sed.Gui —— 图形界面（WinForms，英雄/城镇列表，七个英雄页签全部可编辑，城镇驻军可编辑）
- etc/i18n —— 翻译模板与各语言翻译文件

## 构建

固定使用 .NET SDK 9.0.103（见 global.json），命令行构建走 H3sed.sln：

    dotnet build H3sed.sln

H3sed.slnx 需要 SDK 9.0.200 以上才能读取，用 SDK 9.0.103 构建请用 H3sed.sln。

## 命令行

    h3sed-cs info SAVEGAME...              显示存档信息
    h3sed-cs export SAVEGAME... [-f fmt]   导出英雄数据 (csv/html/json/yaml)
    h3sed-cs set SAVEGAME -h HERO -f F=V   修改英雄数值并写回（原版没有的补充命令）
    h3sed-cs dump SAVEGAME... [-o FILE]    导出完整数据 JSON（用于比对测试）
    h3sed-cs langs                         列出可用语言及其翻译文件
    h3sed-cs i18n extract [-o FILE]        从源代码生成翻译模板
    h3sed-cs i18n update [FILE...]         把新文案并入翻译文件，保留已有译文

    --lang CODE   切换界面语言（en、zh …）
    --po FILE     额外挂载一个翻译文件，覆盖同名条目

`set` 可改的字段：attack、defense、power、knowledge、level、exp、mana_left、
movement_left、movement_total、spellbook、ballista、ammo、tent。改主属性时会同步
调整基础值与游戏内显示值，与原版界面里的改法一致。加 `-s` 可以按条件批量改多名英雄。

## 验证状态

解析和写回都跟 Python 原版逐字段、逐字节比对过。测试集为游戏目录
`I:\games\Heroes3\Games` 里的全部 9 个真实存档（Horn of the Abyss，215 名英雄），
外加合成测试存档（sod、roe）：

- 读取比对：9 个存档 C# 与 Python 的解析结果完全一致（work/batch_verify.py）。
- 写回往返：给一名英雄改等级和攻击力、改回原值再保存，结果与原始文件逐字节相同
  （work/roundtrip2.py，9/9 通过）。
- 写路径保真：同一处修改，C# 写出的解压字节与 Python 写出的完全相同（work/rt_py.py）。
- 图形界面写回：界面内改一名英雄攻击力 +3 并保存，字节级只有该英雄记录内
  1 个字节变化，其余全部一致（work/guicmp.py，无头自测驱动）。
- 图形界面全功能编辑：一次跑完技能+1、军队改兵、戴头盔、背包+1、法术+1、城镇驻军
  改兵并保存，C# 读回与 Python 原版读回逐字段一致，解压字节差异全部落在被改的英雄
  和城镇记录内（work/verify_all.py，无头驱动 H3SED_TEST_ALL）。
- 城镇记录：HotA 1.80 把城镇结构改成 567 字节加名字文本，且名字长度按字节计（中文名
   4 个字占 8 字节）。六个真实存档读出 22 个城镇，阵营、种族、坐标、驻军与 Python 版
  逐项一致；改驻军写盘后用 Python 版独立读回，城镇与兵种格数量不变，只有被改的一格变化
  （work/csedits.py、work/csrt.py）。

两个已修复的编号坑：

- 神器、生物、法术在存档里共用一套编号（例如 98 既是神器 Boots of Speed 也是生物
  Gnoll），按编号反查名字必须各查各的表，不能混在一张表里。
- 法术卷轴的编号是 8 字节（法术编号左移 32 位再加卷轴类型 0x01）。早期用 32 位
  整数读 8 字节时高位绕回低位，`Spell Scroll: Misfortune` 会被错认成 `Spyglass`；
  现改用 64 位读取（ByteUtil.Bytoi64）。

## 图形界面

    H3sed.Gui.exe [SAVEGAME]        直接双击打开，或带存档路径参数启动

左上角下拉框在英雄/城镇两种模式间切换。英雄模式：左侧英雄列表（可搜索，
级别/攻击力/阵营等直接可见，已修改的行黄底标示），右侧七个页签全部可编辑：

菜单下方是地图信息条（与原版位置一致）：左边“地图: 地图名”，右边“游戏版本: …”，
下面一整块可滚动的“描述:”文本框显示地图说明。

直接点“阵营”表头弹出复选框列表（与 Excel 的列筛选一致）：勾选哪些阵营就只显示
这些阵营的英雄，全部勾选即不过滤，列表带全选/清空按钮；筛选生效时表头显示 ▾
标记。其余列仍用点表头排序，城镇模式同样支持点表头按阵营筛选。

- 概况：姓名、阵营、状态、位置、传记（只读）。
- 属性：主属性、等级、经验值（含相互换算按钮，与原版一致）、魔力、移动力、战争机器。
- 技能：每行一个技能，等级下拉（初级/高级/专家级），上移/下移/移除，底部选技能点添加。
- 军队：7 个槽位，生物下拉+数量，上移/下移/清空。
- 装备：头盔到侧槽 5 共 14 格，下拉列表按槽位类别过滤（侧槽含卷轴），改戴头盔等
  会按神器加成同步重算主属性（与原版规则一致）。
- 背包：64 格神器下拉。
- 法术：多列复选框，全选/清空。

城镇模式：左侧城镇列表（名称/阵营/类型/位置），右侧概况页显示阵营、类型、位置、
驻守与访问英雄（只读），军队页编辑驻军（同英雄军队编辑器）。
所有编辑即时生效并标黄对应行，保存时自动留每日备份（与原版规则相同）。

面向自动化测试的两个隐藏模式：

    H3sed.Gui.exe --selftest SAVEGAME      无窗口构建全部界面并读取存档，退出码 0 即通过
    H3sed.Gui.exe --screenshot PNG SAVEGAME  把窗口移到屏幕外真正渲染后存图
    环境变量 H3SED_SHOT_TAB=N 切换截图时选中的页签；H3SED_SHOT_TOWN=N 改截城镇
    第 N 个的驻军页；H3SED_SHOT_FACTION=阵营名 只保留该阵营的行；H3SED_TEST_SAVE=path
    让 selftest 额外执行一次“改攻击力+3 → 应用 → 另存”；H3SED_TEST_ALL=path
    执行一次覆盖全部编辑区的批量修改并另存。

效果图：docs\edit-main.png（英雄列表）、edit-skills.png、edit-army.png、
edit-equipment.png、edit-inventory.png、edit-spells.png、edit-town.png（城镇驻军）、
edit-filter.png（阵营筛选只留 Red Player）。

## 界面文案与翻译

所有界面文案都以英文原文作为标识，写在代码里时套一层标记：

    Console.WriteLine(I18n.T("File not found"));
    Console.Error.WriteLine(I18n.TF("Wrote {0} of {1} bytes", path, size));

程序启动时按系统界面语言自动选择翻译（中文系统即走 zh），找不到就退回英文。

### 翻译文件放在哪里

按顺序搜索以下目录，先找到的生效：

1. 环境变量 H3SED_I18N 指定的目录（多个用路径分隔符分开）
2. 程序目录下的 i18n\\
3. 程序目录下的 etc\\i18n\\
4. 程序上一级目录的 i18n\\

文件名形如 h3sed.zh.po 或 h3sed.zh.mo，语言代码取自文件名，也可写在文件头的
Language 字段里。--po 可以临时挂载任意位置的翻译文件，挂载多个同语言文件时
后挂载的条目覆盖先前的，可以用来改词或补漏。

### 新增一门语言

    h3sed-cs i18n extract                          # 生成 etc/i18n/h3sed.pot
    copy etc\i18n\h3sed.pot etc\i18n\h3sed.de.po   # 复制成目标语言
    h3sed-cs i18n update etc\i18n\h3sed.de.po      # 补齐文案清单

然后编辑 h3sed.de.po，在文件头写上 Language: de 和 Language-Name，逐条填写 msgstr。
留空的条目自动显示英文。

### 程序改了文案之后

    h3sed-cs i18n extract      # 更新模板
    h3sed-cs i18n update       # 更新 etc/i18n 下所有 .po，保留已有译文

### 约定

- 文案标识就是英文原文，因此改英文写法等于换了一个标识，旧译文会失效。
- {0} 这类占位符在运行时填充，译文里必须保留。
- 导出文件（csv/json/yaml）的字段名属于数据键，不参与翻译；界面提示才翻译。
- 翻译文件用 UTF-8 保存。
