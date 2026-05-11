namespace WpfPilot;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Newtonsoft.Json;
using WpfPilot.AppDriverPayload;
using WpfPilot.Assert;
using WpfPilot.Contracts;
using WpfPilot.Interop;
using WpfPilot.Utility.WpfUtility;

public class Element
{
	// Public constructor to support inheritance.
	public Element(Element other)
	{
		_ = other ?? throw new ArgumentNullException(nameof(other));

		TargetId = other.TargetId;
		TypeName = other.TypeName;
		ChildIds = other.ChildIds;
		Properties = other.Properties;
		TargetIdToElement = other.TargetIdToElement;
		Channel = other.Channel;
		Matcher = other.Matcher;
		TryFixStaleElement = other.TryFixStaleElement;
		OnAction = other.OnAction;
		OnAccessProperty = other.OnAccessProperty;
		EnsureElementGraph = other.EnsureElementGraph;
		ParentId = other.ParentId;

		// Register the element so it receives updates.
		TargetIdToElement[TargetId].Add(this);
	}

	// Internal constructor managed by `AppDriver`.
	internal Element(
		string targetId,
		string typeName,
		string? parentId,
		IReadOnlyList<string> childIds,
		IReadOnlyDictionary<string, object> properties,
		IReadOnlyDictionary<string, List<Element>> targetIdToElement,
		NamedPipeClient channel,
		Action<Element> tryFixStaleElement,
		Action onAction,
		Action<string> onAccessProperty,
		Action ensureElementGraph)
	{
		TargetId = targetId ?? throw new ArgumentNullException(nameof(targetId));
		TypeName = typeName ?? throw new ArgumentNullException(nameof(typeName));
		Properties = properties ?? throw new ArgumentNullException(nameof(properties));
		ChildIds = childIds ?? throw new ArgumentNullException(nameof(childIds));
		TargetIdToElement = targetIdToElement ?? throw new ArgumentNullException(nameof(targetIdToElement));
		Channel = channel ?? throw new ArgumentNullException(nameof(channel));
		TryFixStaleElement = tryFixStaleElement ?? throw new ArgumentNullException(nameof(tryFixStaleElement));
		OnAction = onAction ?? throw new ArgumentNullException(nameof(onAction));
		OnAccessProperty = onAccessProperty ?? throw new ArgumentNullException(nameof(onAccessProperty));
		EnsureElementGraph = ensureElementGraph ?? throw new ArgumentNullException(nameof(ensureElementGraph));
		ParentId = parentId;
	}

	public virtual Element Click() =>
		DoClick("Left");

	public virtual Element RightClick() =>
		DoClick("Right");

	public virtual Element DoubleClick()
	{
		return RaiseEvent<UIElement>(_ => new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, Environment.TickCount, MouseButton.Left)
		{
			RoutedEvent = Control.MouseDoubleClickEvent,
		});
	}

	public virtual Element Focus()
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new FocusCommandRequest(TargetId));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	public virtual Element Select()
	{
		return DoKnownOperation("Select");
	}

	public virtual Element Expand()
	{
		return DoKnownOperation("Expand");
	}

	public virtual Element Collapse()
	{
		return DoKnownOperation("Collapse");
	}

	public virtual Element SelectText(string text)
	{
		var currentText = (string) Properties["Text"];
		var startIndex = currentText.IndexOf(text, StringComparison.Ordinal);

		// If the text does not exist in the current text, then just set the text.
		if (startIndex == -1)
		{
			SetProperty("SelectedText", text);
			return this;
		}

		SetProperty("SelectionStart", startIndex);
		SetProperty("SelectionLength", text.Length);
		return this;
	}

	public virtual Element Check()
	{
		return DoKnownOperation("Check");
	}

	public virtual Element Uncheck()
	{
		return DoKnownOperation("Uncheck");
	}

	public virtual Element ScrollIntoView()
	{
		return DoKnownOperation("BringIntoView");
	}

	public virtual Element AcceptDialog()
	{
		return DoKnownOperation("AcceptDialog");
	}

	public virtual Element CancelDialog()
	{
		return DoKnownOperation("CancelDialog");
	}

	public virtual Element Type(string text)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new TypeTextCommandRequest(text, TargetId));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	/// <summary>
	/// Gets a screenshot of the element and saves it to the given path. The code will briefly attempt to wait for the element to be idle before taking the screenshot.
	/// <code>
	/// ✏️ element.Screenshot(@"C:\screenshot.png");
	/// </code>
	/// </summary>
	public virtual Element Screenshot(string fileOutputPath)
	{
		_ = fileOutputPath ?? throw new ArgumentNullException(nameof(fileOutputPath));
		fileOutputPath = Environment.ExpandEnvironmentVariables(fileOutputPath);
		fileOutputPath = Path.GetFullPath(fileOutputPath);

		TryFixStaleElementIfNecessary();

		var start = Environment.TickCount;
		dynamic? previousResponse = null;
		while (Environment.TickCount - start < 5000)
		{
			dynamic? GetResponse() => Channel.GetResponse(new ScreenshotCommandRequest(
				Path.GetExtension(fileOutputPath).Replace(".", ""), // "png", "jpg", etc.
				TargetId));
			var response = RetryIfStale(GetResponse);

			if (previousResponse != null && previousResponse!.Base64Screenshot == response!.Base64Screenshot)
			{
				SaveImage(Convert.FromBase64String(response!.Base64Screenshot));
				return this;
			}

			previousResponse = response;
			Task.Delay(500).GetAwaiter().GetResult();
		}

		SaveImage(Convert.FromBase64String(previousResponse!.Base64Screenshot));

		void SaveImage(byte[] bytes)
		{
			// Ensure directories exist and save the image.
			var folders = Path.GetDirectoryName(fileOutputPath);
			Directory.CreateDirectory(folders);
			File.WriteAllBytes(fileOutputPath, bytes);
		}

		return this;
	}

	/// <summary>
	/// Gets a screenshot of the element. Returns the bytes of the image. The code will briefly attempt to wait for the element to be idle before taking the screenshot.
	/// <code>
	/// element.Screenshot(out var bytes);
	/// File.WriteAllBytes(@"C:\test-pic.jpg", bytes);
	/// </code>
	/// </summary>
	public virtual Element Screenshot(out byte[] screenshotBytes, ImageFormat format = ImageFormat.Jpeg)
	{
		TryFixStaleElementIfNecessary();

		var start = Environment.TickCount;
		dynamic? previousResponse = null;
		while (Environment.TickCount - start < 5000)
		{
			dynamic? GetResponse() => Channel.GetResponse(new ScreenshotCommandRequest(format.ToString().ToLowerInvariant(), TargetId));
			var response = RetryIfStale(GetResponse);

			if (previousResponse != null && previousResponse!.Base64Screenshot == response!.Base64Screenshot)
			{
				screenshotBytes = Convert.FromBase64String(response!.Base64Screenshot);
				return this;
			}

			previousResponse = response;
			Task.Delay(500).GetAwaiter().GetResult();
		}

		screenshotBytes = Convert.FromBase64String(previousResponse!.Base64Screenshot);
		return this;
	}

	/// <summary>
	/// Gets a screenshot of the element. Returns the bytes of the image. The code will briefly attempt to wait for the element to be idle before taking the screenshot.
	/// <code>
	/// var bytes = element.Screenshot();
	/// File.WriteAllBytes(@"C:\test-pic.jpg", bytes);
	/// </code>
	/// </summary>
	public byte[] Screenshot(ImageFormat format = ImageFormat.Jpeg)
	{
		Screenshot(out var bytes, format);
		return bytes;
	}

	/// <summary>
	/// <code>
	/// ✏️ element.RaiseEvent(() => new RoutedEventArgs(ButtonBase.ClickEvent));
	/// </code>
	/// </summary>
	public virtual Element RaiseEvent<TInput>(Expression<Func<TInput, RoutedEventArgs>> code)
		where TInput : UIElement
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new RaiseEventCommandRequest(TargetId, Eval.SerializeCode(code)));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	/***************** non-async versions of `Invoke`. *****************/

	/// <summary>
	/// Executes the given expression on the underlying control and returns the result.
	/// <code>
	/// ✏️ myCustomControl.Invoke&lt;CustomControl, FormResult&gt;(x => x.ResetForm());
	/// ✏️ calendar.Invoke&lt;Calendar, DayOfWeek&gt;(x => x.FirstDayOfWeek);
	/// </code>
	/// </summary>
	/// <typeparam name="TInput">The type of the underlying control. E.G. Button, MenuItem, CheckBox, or a custom control.</typeparam>
	/// <typeparam name="TOutput">The result type of the expression call.</typeparam>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The result of the expression call.</returns>
	/// <exception cref="SerializationException">
	/// The result was not JSON serializable over the wire. In this case, consider returning a subset of the object, instead of the entire object.
	/// E.G.
	/// myCustomForm.Invoke&lt;CustomForm, FormViewModel&gt;(x => x.ViewModel) becomes
	/// myCustomForm.Invoke&lt;CustomForm, bool&gt;(x => x.ViewModel.HasSubmitted)
	/// Another option is not returning the result by calling the non-return version of Invoke.
	/// </exception>
	/// <exception cref="TimeoutException">
	/// The Invoke expression ran for too long and was cut short.
	/// </exception>
	public TOutput Invoke<TInput, TOutput>(Expression<Func<TInput, TOutput>> code, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		var response = RetryIfStaleInvoke(GetResponse, throwOnUnserializable: true, nameof(Invoke));
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);
		var result = (TOutput) responseValue;

		OnAction();
		return result!;
	}

	/// <summary>
	/// Executes the given expression on the underlying control and returns the result.
	/// <code>
	/// ✏️ myCustomControl.Invoke&lt;CustomControl, FormResult&gt;(x => x.ResetForm(), out var resetFormResult);
	/// ✏️ calendar.Invoke&lt;Calendar, DayOfWeek&gt;(x => x.FirstDayOfWeek, out var firstDayOfWeek);
	/// </code>
	/// </summary>
	/// <typeparam name="TInput">The type of the underlying control. E.G. Button, MenuItem, CheckBox, or a custom control.</typeparam>
	/// <typeparam name="TOutput">The result type of the expression call.</typeparam>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="result">The output variable that holds the result of the expression call.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The element so additional methods can be chained and the result of the expression call in the out variable.</returns>
	/// <exception cref="SerializationException">
	/// The result was not JSON serializable over the wire. In this case, consider returning a subset of the object, instead of the entire object.
	/// E.G.
	/// myCustomForm.Invoke&lt;CustomForm, FormViewModel&gt;(x => x.ViewModel) becomes
	/// myCustomForm.Invoke&lt;CustomForm, bool&gt;(x => x.ViewModel.HasSubmitted)
	/// Another option is not returning the result by calling the non-return version of Invoke.
	/// </exception>
	/// <exception cref="TimeoutException">
	/// The Invoke expression ran for too long and was cut short.
	/// </exception>
	public virtual Element Invoke<TInput, TOutput>(Expression<Func<TInput, TOutput>> code, out TOutput result, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		var response = RetryIfStaleInvoke(GetResponse, throwOnUnserializable: true, nameof(Invoke));
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);
		result = (TOutput) responseValue;

		OnAction();
		return this;
	}

	/// <summary>
	/// Executes the given expression on the underlying control.
	/// <code>
	/// ✏️ calendar.Invoke&lt;Calendar&gt;(x => x.ResetCalendar());
	/// </code>
	/// </summary>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The element so additional methods can be chained.</returns>
	/// <exception cref="TimeoutException">
	/// The Invoke expression ran for too long and was cut short.
	/// </exception>
	public virtual Element Invoke<TInput>(Expression<Action<TInput>> code, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		RetryIfStaleInvoke(GetResponse, throwOnUnserializable: false, nameof(Invoke));

		OnAction();
		return this;
	}

	/***************** async versions of `Invoke`. *****************/

	/// <summary>
	/// Executes the given async expression on the underlying control and returns the result.<br/>
	/// `await` should not be used in the expression, this is handled by WPF Pilot.
	/// <code>
	/// ✏️ myCustomControl.InvokeAsync&lt;CustomControl, FormResult&gt;(x => x.ResetFormAsync());
	/// ✏️ calendar.InvokeAsync&lt;Calendar, DayOfWeek&gt;(x => x.GetCurrentHolidayAsync());
	/// </code>
	/// </summary>
	/// <typeparam name="TInput">The type of the underlying control. E.G. Button, MenuItem, CheckBox, or a custom control.</typeparam>
	/// <typeparam name="TOutput">The result type of the expression call.</typeparam>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The result of the expression call.</returns>
	/// <exception cref="SerializationException">
	/// The result was not JSON serializable over the wire. In this case, consider returning a subset of the object, instead of the entire object.
	/// E.G.
	/// myCustomForm.InvokeAsync&lt;CustomForm, FormViewModel&gt;(x => x.GetViewModelAsync()) becomes
	/// myCustomForm.Invoke&lt;CustomForm, bool&gt;(x => x.GetHasSeenHolidayNewsAsync())
	/// Another option is not returning the result by calling the non-return version of InvokeAsync.
	/// </exception>
	/// <exception cref="TimeoutException">
	/// The InvokeAsync expression ran for too long and was cut short.
	/// </exception>
	public TOutput InvokeAsync<TInput, TOutput>(Expression<Func<TInput, Task<TOutput>>> code, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		var response = RetryIfStaleInvoke(GetResponse, throwOnUnserializable: true, nameof(InvokeAsync));
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);
		var result = (TOutput) responseValue;

		OnAction();
		return result!;
	}

	/// <summary>
	/// Executes the given async expression on the underlying control and returns the result.<br/>
	/// `await` should not be used in the code expression, this is handled by WPF Pilot.
	/// <code>
	/// ✏️ myCustomControl.InvokeAsync&lt;CustomControl, FormResult&gt;(x => x.ResetFormAsync());
	/// ✏️ calendar.InvokeAsync&lt;Calendar, DayOfWeek&gt;(x => x.GetCurrentHolidayAsync());
	/// </code>
	/// </summary>
	/// <typeparam name="TInput">The type of the underlying control. E.G. Button, MenuItem, CheckBox, or a custom control.</typeparam>
	/// <typeparam name="TOutput">The result type of the expression call.</typeparam>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="result">The output variable that holds the result of the expression call.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The element so additional methods can be chained and the result of the expression call in the out variable.</returns>
	/// <exception cref="SerializationException">
	/// The result was not JSON serializable over the wire. In this case, consider returning a subset of the object, instead of the entire object.
	/// E.G.
	/// myCustomForm.InvokeAsync&lt;CustomForm, FormViewModel&gt;(x => x.GetViewModelAsync(), out var viewModel) becomes
	/// myCustomForm.Invoke&lt;CustomForm, bool&gt;(x => x.GetHasSeenHolidayNewsAsync(), out var hasSeenHolidayNews)
	/// Another option is not returning the result by calling the non-return version of InvokeAsync.
	/// </exception>
	/// <exception cref="TimeoutException">
	/// The InvokeAsync expression ran for too long and was cut short.
	/// </exception>
	public virtual Element InvokeAsync<TInput, TOutput>(Expression<Func<TInput, Task<TOutput>>> code, out TOutput result, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		var response = RetryIfStaleInvoke(GetResponse, throwOnUnserializable: true, nameof(InvokeAsync));
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);
		result = (TOutput) responseValue;

		OnAction();
		return this;
	}

	/// <summary>
	/// Executes the given async expression on the underlying control.<br/>
	/// `await` should not be used in the expression, this is handled by WPF Pilot.
	/// <code>
	/// ✏️ calendar.Invoke&lt;Calendar&gt;(x => x.ResetCalendarAsync());
	/// </code>
	/// </summary>
	/// <param name="code">The expression to run on the control.</param>
	/// <param name="timeoutMs">The maximum amount of time to give the expression to execute.</param>
	/// <returns>The element so additional methods can be chained.</returns>
	/// <exception cref="TimeoutException">
	/// The InvokeAsync expression ran for too long and was cut short.
	/// </exception>
	public virtual Element InvokeAsync<TInput>(Expression<Func<TInput, Task>> code, int timeoutMs = 10_000)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(
			new InvokeCommandRequest(TargetId, Eval.SerializeCode(code), timeoutMs),
			timeoutMs: timeoutMs);
		var response = RetryIfStaleInvoke(GetResponse, throwOnUnserializable: false, nameof(InvokeAsync));

		OnAction();
		return this;
	}

	/// <summary>
	/// <code>
	/// ✏️ element.SetProperty("IsOpen", true);
	/// </code>
	/// </summary>
	public virtual Element SetProperty(string propertyName, object? value)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new SetPropertyCommandRequest(
			TargetId,
			propertyName,
			value switch
			{
				Primitive p => WrappedArg<object>.Wrap(p.V),
				_ => WrappedArg<object>.Wrap(value),
			}));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	/// <summary>
	/// <code>
	/// ✏️ element.SetProperty&lt;Button, bool&gt;("IsOpen", x => !x.IsOpen);
	/// </code>
	/// </summary>
	public virtual Element SetProperty<TInput, TOutput>(string propertyName, Expression<Func<TInput, TOutput>> getValue)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new SetPropertyCommandRequest(TargetId, propertyName, Eval.SerializeCode(getValue)));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	/// <summary>
	/// Convenient assertion chaining method for <see cref="Element"/>.<br/>
	/// Full debug information is provided in the exception message.
	/// <code n="samples">
	/// ✏️ element.Assert(x => x["Width"] > 100).Click().Assert(x => x["Text"] == "Clicked!");
	/// </code>
	/// </summary>
	public virtual Element Assert(Expression<Func<Element, bool?>> predicateExpression, int timeoutMs = 10_000)
	{
		if (predicateExpression == null)
			throw new ArgumentNullException(nameof(predicateExpression));

		var parameter = DebugValueExpressionVisitor.GetDebugExpresssion(TypeName, this);
		var assertable = Assertable.FromValueExpression(this, parameter, OnAction);
		assertable.IsTrue(predicateExpression, timeoutMs);

		return this;
	}

	/// <summary>
	/// <code n="samples">
	/// ✏️ element.HasProperty("Text");
	/// </code>
	/// </summary>
	public bool HasProperty(string propName) =>
		Properties.ContainsKey(propName);

	/// <summary>
	/// Gets or sets the value of the specified property. Returns a `Primitive` object, which can be implicitly cast and compared to a string, bool, int, etc.<br/>
	/// <code n="samples">
	/// ✏️ var text = element["Text"];
	/// ✏️ var health = element["HealthBar"] + 5;
	/// ✏️ element["Text"] = "Hello world!";
	/// ✏️ element["IsOpen"] ? "Open popup" : "Closed popup";
	/// </code>
	/// </summary>
	public Primitive this[string propName]
	{
		get
		{
			OnAccessProperty(propName);
			return Properties.ContainsKey(propName) ? new Primitive(Properties[propName]) : Primitive.Empty;
		}
		set => SetProperty(propName, value);
	}

	/// <summary>
	/// <code>
	/// ✏️ element.TypeName -> "Button", "TextBox", etc.
	/// </code>
	/// </summary>
	public string TypeName { get; private set; }

	[JsonIgnore] // Prevents infinite loop when serializing.
	public Element? Parent
	{
		get
		{
			if (ParentId is null)
				return null;

			if (!TargetIdToElement.ContainsKey(ParentId))
				EnsureElementGraph();

			return TargetIdToElement[ParentId][0];
		}
	}

	[JsonIgnore] // Prevents infinite loop when serializing.
	public IReadOnlyList<Element> Child
	{
		get
		{
			if (ChildIds.Any(x => !TargetIdToElement.ContainsKey(x)))
				EnsureElementGraph();

			return ChildIds.Select(x => TargetIdToElement[x][0]).ToList();
		}
	}

	internal void Refresh(
		string typeName,
		IReadOnlyDictionary<string, object> properties,
		string? parentId,
		IReadOnlyList<string> childIds)
	{
		TypeName = typeName;
		Properties = properties;
		ParentId = parentId;
		ChildIds = childIds;
	}

	private Element DoClick(string mouseButton)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new ClickCommandRequest(TargetId, mouseButton));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	private Element DoKnownOperation(string operation)
	{
		TryFixStaleElementIfNecessary();
		dynamic? GetResponse() => Channel.GetResponse(new KnownOperationCommandRequest(TargetId, operation));
		RetryIfStale(GetResponse);

		OnAction();
		return this;
	}

	private dynamic? RetryIfStale(Func<dynamic?> getResponse)
	{
		var response = getResponse();
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);

		if (responseValue is string s1 && s1 == ProtocolConstants.Statuses.StaleElement)
		{
			TryFixStaleElement(this);
			response = getResponse();
		}

		responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value);
		if (responseValue is string s2 && s2 == ProtocolConstants.Statuses.StaleElement)
			throw new InvalidOperationException("Element is no longer in the Visual Tree.");

		return response;
	}

	private dynamic? RetryIfStaleInvoke(Func<dynamic?> getResponse, bool throwOnUnserializable, string caller)
	{
		var response = getResponse();
		var responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value) as string;

		if (responseValue == ProtocolConstants.Statuses.PendingResult)
			throw new TimeoutException($"{caller} timeout.");
		if (throwOnUnserializable && responseValue == ProtocolConstants.Statuses.UnserializableResult)
			throw new SerializationException($"Unserializable {caller} result received.");

		// Try again on stale element.
		if (responseValue == ProtocolConstants.Statuses.StaleElement)
		{
			TryFixStaleElement(this);

			response = getResponse();
			responseValue = PropInfo.GetPropertyValue(response, ProtocolConstants.Properties.Value) as string;
			if (responseValue == ProtocolConstants.Statuses.PendingResult)
				throw new TimeoutException($"{caller} timeout.");
			if (throwOnUnserializable && responseValue == ProtocolConstants.Statuses.UnserializableResult)
				throw new SerializationException($"Unserializable {caller} result received.");
			if (responseValue == ProtocolConstants.Statuses.StaleElement)
				throw new InvalidOperationException("Element is no longer in the Visual Tree.");
		}

		return response;
	}

	private void TryFixStaleElementIfNecessary()
	{
		var isStale = !TargetIdToElement.ContainsKey(TargetId);
		if (isStale)
			TryFixStaleElement(this);
	}

	internal string TargetId { get; set; } // Dynamic ID. It is not stable across runs or major tree changes.
	internal NamedPipeClient Channel { get; }
	internal Action OnAction { get; }
	internal IReadOnlyDictionary<string, object> Properties { get; set; }
	internal string? ParentId { get; set; }
	internal IReadOnlyList<string> ChildIds { get; set; }
	internal Func<Element, bool?>? Matcher { get; set; }

	private IReadOnlyDictionary<string, List<Element>> TargetIdToElement { get; set; }
	private Action<Element> TryFixStaleElement { get; }
	private Action<string> OnAccessProperty { get; }
	private Action EnsureElementGraph { get; }
}
