# h3sed-cs

《英雄无敌3》存档编辑器 h3sed 的 C# (.NET) 移植，只做 Windows 版。h3sed 的原版实现见
https://github.com/suurjaak/h3sed ，本程序是参考它的实现修改而来的（修改者 supercloud）。
解析与写回跟 Python 原版逐字段、逐字节一致；界面用 WinForms，控件尺寸一律按显示器 DPI 相对计算。

发行出来的可执行文件叫 H3SaveEditor.exe（图形界面）和 H3SaveEditor.cli.exe（命令行）。

两份文档分工：本文件讲怎么用和怎么构建；改代码要看的内部实现、测试钩子、回归清单、
城镇建筑位号的校准过程都在 [DEVELOPMENT.md](DEVELOPMENT.md)，需求条目逐条对照在 [docs/需求与实现对照.md](docs/需求与实现对照.md)。

    src/H3SaveEditor.Core        存档解析与写回、游戏数据表、导出、翻译层
    src/H3SaveEditor.Gui         图形界面（WinForms），含 BuildingGraphView 自绘控件
    src/H3SaveEditor.Cli         命令行程序 H3SaveEditor.cli
    src/H3SaveEditor.Core/Data   H3SaveEditor.json（游戏数据）、H3SaveEditor_zh.names（数据名中文对照）
    etc/i18n              翻译模板 H3SaveEditor.pot 与各语言 .po
    docs                  需求对照文档、界面效果图

## 构建

需要 .NET SDK 9.0.103。仓库根的 global.json 把它钉死（rollForward=disable），命令行构建走
H3SaveEditor.sln：

    dotnet build H3SaveEditor.sln

H3SaveEditor.slnx 要 SDK 9.0.200 以上才读得了，用 9.0.103 时别拿它构建。产出：

    src\H3SaveEditor.Gui\bin\Debug\net9.0-windows\H3SaveEditor.exe
    src\H3SaveEditor.Cli\bin\Debug\net9.0-windows\H3SaveEditor.cli.exe

翻译文件与数据名对照会随构建复制到输出目录的 i18n\，所以改了翻译必须重新构建。

## 图形界面

    H3SaveEditor.exe [SAVEGAME]        双击打开，或带存档路径启动

工具栏四个按钮：打开、保存、另存为、关于。「关于」里是程序名、版本、运行环境和已挂载的翻译文件，出错时报障要用的就是这几行。下面依次是地图信息区（地图名、游戏版本、可滚动的
地图描述）、左侧列表、右侧编辑器、底部状态栏。没打开存档时这些区域也显示，只是内容为空。

左侧列表用「英雄」「城镇」两个页签切换。英雄列表列出姓名、阵营、等级、攻击、防御、力量、
知识、移动力(剩余/总)、魔力、状态；城镇列表列出城镇、阵营、类型、位置。点表头排序；
点「阵营」表头弹出复选框筛选（与 Excel 的列筛选一致），勾完立刻生效，弹窗里有全选、
清空、确定，筛选生效时表头带 ▾ 标记。改过的行黄底标示。
没有主人的英雄（阵营显示「中立」）默认不列出来，在筛选里勾上「中立」或者按「全选」才会显示；城镇列表不受
影响，两个列表的阵营勾选各存各的，没有主人的城镇照样列出来。

右侧英雄页签七个，全部可编辑。窗口窄的时候军队、装备、属性这三页放不下，底部和右侧会出滚动条，拖一下就能看到全部控件。

    概况    姓名、阵营、状态、位置、传记（只读）
    属性    攻击、防御、力量、知识、等级与经验值（含按等级/按经验值互算，与原版一致）、
            魔力、移动力、战争机器（弩车或大炮下拉）
    技能    每行一个技能，等级下拉（初级/中级/高级），行末 ... 菜单可以换技能或删行，
            另有上移、下移、删除，底部选技能点添加
    军队    7 个槽位，每行是 编号、生物下拉、... 菜单、数量，支持上移、下移、删除；
            ... 菜单按阵营列出可换的兵种，也能把这一格清掉
    装备    头盔到侧槽 5 共 14 格，下拉按槽位类别过滤（侧槽含卷轴）；改戴头盔等会按
            神器加成重算主属性（与原版规则一致）；组合宝物需要的槽位已被占用时该条目禁用
    背包    64 格神器下拉，三列复选框列表；下拉里组合宝物带（组合宝物）标注；
            行菜单可以在装备栏与背包之间互送、拆解组合宝物，送出后占用的装备格随之释放
    法术    多列复选框，全选、清空

城镇页签三个：概况（名称、阵营、类型、位置、驻守与访问英雄，只读）、军队（编辑驻军，
用的是英雄军队那个编辑器）、建筑。建筑页把该阵营能建的全部建筑画成一棵带复选框的树，
按前置依赖分层，前置在上、后置在下：

    勾选一个建筑，会把它连同还缺的前置一起建起来；取消一个建筑，会把建在它上面的那些
    一起拆掉；两种情况都会在状态栏列出连带改动的名字。
    没建且前置不全的行会在后面注明（需要：某某）。
    被上级替代的档位（比如已经有 4 级魔法行会时的 1-3 级）按已建打勾，单独取消会被拒绝
    并提示先拆上级。
    选中一行时，右侧因果图画出到这一级为止的建造链，从最底层前置指到选中项；已建与未建
    用不同颜色的框，实线虚线的含义写在图例里。
    存档版本太老、建筑字段读不出来的城镇，整棵树禁用并给出提示。

列表区第三个页签是阵营：列出每个玩家的七项资源（木材、水银、矿石、硫磺、水晶、宝石、黄金）
和合计，点表头按任意列排序。选中一行后右边是资源页，七项都可以改，改过的行标黄，
保存时才写进存档。存档本身不保存玩家名称，所以按游戏里的玩家编号显示。
玩家的名字就是游戏给该玩家的颜色：红色、蓝色、棕色、绿色、橙色、紫色、青色、粉色。这张表来自
数据里的 player_factions，跟英雄列表里「红色 玩家」用的是同一张，所以两处口径一致；第一列直接显示
颜色名，字也用对应的颜色画。资源页顶部同时给出「玩家 N（颜色）」，点第一列仍按玩家序号排。
颜色值是接近游戏画面的近似值，不是从调色板里读出来的。
英雄列表和城镇列表的行也用同一个颜色：谁拥有的就画成谁的颜色，中立（没人拥有）保持普通字色。
被选中的那一行字色会临时回到系统高亮字色，免得蓝字压在蓝色选中条上看不清，取消选中就恢复。

状态栏显示当前存档的保存时间（yyyy-MM-dd HH:mm）和文件大小。保存时自动留每日备份，
与原版规则相同。
有改动还没写盘时关闭会拦一下：是（先保存再关，保存失败就不关）、否（丢掉改动直接关）、
取消（留在窗口里继续改）。

窗口大小位置、左右分隔条、两个列表的每一列列宽都会记住，退出后写进

    %APPDATA%\h3sed\gui.settings        （H3SED_SETTINGS_PATH 可以改这个路径）

第一次启动没有配置文件时用 1024x768。所有控件尺寸走 DPI 缩放，高分屏下不会缩成一团。

运行免安装的发行包需要装好 .NET 9 的 Windows 桌面运行时；想要不用装运行时的版本，
按 [DEVELOPMENT.md](DEVELOPMENT.md) 里的发布命令加 -r win-x64 --self-contained 重新发布。

## 命令行

    H3SaveEditor.cli info SAVEGAME...                         显示存档信息
    H3SaveEditor.cli export SAVEGAME... [-f fmt] [-s TEXT] [-o FILE]
                                                    导出英雄数据，fmt 取 csv、html、json、yaml，
                                                    默认 yaml；-s 按条件筛英雄，写法像 skill=Luck
    H3SaveEditor.cli set SAVEGAME -h HERO -f F=V [-s TEXT]   改数值并写回，例如 attack=25（原版没有的补充命令）
    H3SaveEditor.cli dump SAVEGAME... [-o FILE]              导出整份存档的确定性 JSON，用来跟 Python 版比对
    H3SaveEditor.cli langs                                    列出可用语言和已挂载的翻译文件
    H3SaveEditor.cli i18n extract [-o FILE]                   从源码生成翻译模板
    H3SaveEditor.cli i18n update [FILE...]                    把新文案并入 .po，保留已有译文
    
    --lang CODE       界面语言（en、zh）
    --po FILE         额外挂载一个翻译文件（.po 或 .mo），同语言后挂载的条目覆盖先前的

set 能改的字段：attack、defense、power、knowledge、level、exp、mana_left、movement_left、
movement_total、spellbook、ballista、ammo、tent。改主属性时基础值和游戏内显示值一起改，
跟原版界面里的改法一致。字段名写错会把可选项全部列出来。

## 翻译

界面文案和游戏里的名字（生物、法术、技能、城镇、阵营、宝物、建筑、槽位名）分两套文件，
改之前先确认要改的是哪一套：界面文案在 etc\i18n 的 .po 里，游戏里的名字在
src/H3SaveEditor.Core/Data/H3SaveEditor_zh.names 里，两边都不重复收录，所以 .po 里查不到宝物名是正常的。

界面翻译按系统语言自动选（中文系统走 zh），没有对应文件就退回英文。翻译文件按下面的
顺序搜索，先找到的生效：

    1. 环境变量 H3SED_I18N 指定的目录（多个用路径分隔符分开）
    2. 程序目录下的 i18n\
    3. 程序目录下的 etc\i18n\
    4. 程序上一级目录的 i18n\

语言代码取自文件名，形如 H3SaveEditor.zh-cn.po（文件头写 Language: zh-cn），支持 .po 和 .mo；旧名 h3sed.<lang>.po 仍能识别，同一语言两个都在时新名优先。
新增一门语言：

    H3SaveEditor.cli i18n extract
    copy etc\i18n\H3SaveEditor.pot etc\i18n\H3SaveEditor.de.po
    H3SaveEditor.cli i18n update etc\i18n\H3SaveEditor.de.po

然后编辑那个 .po 逐条填 msgstr，留空的条目自动显示英文。改 .po 之后要重新构建才生效；
只想临时改词，可以直接改输出目录 i18n\ 里的副本，或者用 --po 挂载一个自己的文件。

数据名对照是 UTF-8 纯文本，可以直接编辑：输出目录的 i18n\H3SaveEditor_zh.names 或
H3SED_I18N 目录里的同名文件会覆盖程序内置的那份，不用重新构建。格式与实现细节见
[DEVELOPMENT.md](DEVELOPMENT.md)。

两条约定：界面文案只进 .po，数据名只进 names，两边都写就会出现一处中文一处英文；
导出文件（csv/json/yaml）的字段名属于数据键，不参与翻译。
