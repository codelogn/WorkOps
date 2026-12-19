# Seven-day weather widget

Open the WorkOps Control Bar (Ctrl+Shift+B by default) and select **Weather**.
Enter a city and press **Save** or Enter. Open-Meteo's first city match is used;
the resolved city and country appear above the forecast so you can check it.
The widget shows today and the next six days in the city's local time, with a
condition icon and label, and maximum / minimum temperatures. Today is highlighted.

Select **°C / °F** to switch units without downloading the forecast again.
The first unit is Fahrenheit for US regional settings, Celsius otherwise.
The city, unit and window position are remembered. Drag the Weather heading to move it.
Close with × and reopen from the Control Bar.

Forecasts refresh every 45 minutes while the widget is open. The last successful
forecast is saved locally and kept quietly if an update fails; **Updated** shows
when that data was fetched, so old data is not mistaken for a new forecast.
Changing to an unknown city never shows another city's cached forecast.
No location permissions or API key are needed. City names and resolved coordinates
are sent to [Open-Meteo](https://open-meteo.com/), which supplies the weather data.

The widget uses the app background color and opacity, and the standard widget
display-mode setting (`Widget.Weather.Mode`, default `Normal`).
