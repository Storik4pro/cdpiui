# App filter

[Zapret 2](cdpiui://Store/Catalog/CSZTBN062) version 1.0.9 or later can limit traffic processing to selected apps. This setting applies to all Zapret 2 presets.

1. Open [Enable for selected apps](cdpiui://Tools/AppFilter) and select **Zapret 2**.
2. Select **Set up for selected apps** and click **Next**.
3. On the app selection step, search by name, process or path and check the apps you want. Switch between **All apps** and **Selected** to review your selection; searching does not remove previously selected apps.
4. If an app is missing, click **Add manually** and enter its process name (for example `firefox.exe`) or select an executable file using **Choose EXE**. Click **Next** when at least one app is selected.
5. Choose a filter mode and click **Save**. If Zapret 2 is already running, click **Restart component**.

To remove the restriction, select **Setup for entire system (default)** on the first step and click **Save**. The wizard keeps your previously saved app list.

## Choosing a mode

- **Keep preset filters**. All preset rules apply to the selected apps. For example, if the site list contains only `example.com`, the filter will not add other sites.
- **Replace site and IP lists**. Zapret 2 ignores these lists and their exclusions. Port and protocol rules still apply.

## If an app is missing traffic

Check the process name on the **Details** tab in Task Manager. An app may use a separate process for network connections. File paths and letter case do not affect matching.

Reconnect after starting Zapret 2. If Zapret 2 cannot identify the process, it leaves the connection untouched.

For proxy components, open [Proxy setup](cdpiui://Tools/Proxy) and select **Setup via ProxiFyre**.
