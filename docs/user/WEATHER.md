# Weather widget

The Windows and Mac widgets show seven local calendar days from Open-Meteo.
Set your city and Celsius/Fahrenheit preference in the widget (Windows) or
Settings (Mac). Forecasts, including current conditions, are cached for 45 minutes;
an offline forecast can be older, as shown by its update timestamp.

- **Move:** drag any non-interactive area: background, border, heading, or day row.
  Buttons, the city input, and the Open-Meteo link keep their normal actions.
- **Restore:** the position is saved locally. If monitors change, the widget is
  moved onto the nearest monitor's working area, including monitors left of or
  above the primary display. Gaps between monitors aren't treated as visible space.
  If the widget is larger than a monitor, its top-left corner remains accessible.
- **Current weather:** hover anywhere over the widget to see “Now …, feels like …”.
  Click **Today** to pin that same small line below the heading; click again to hide it.
  Dragging a day row still moves the widget. Switching units updates the current
  and seven-day temperatures together without another request.

Some cached/offline forecasts or provider responses don't contain current conditions.
In that case there is no current-temperature line or tooltip; the daily forecast
continues to work. “Now” is the provider's latest cached observation, not a live sensor.
Windows and Mac keep separate local window positions.
