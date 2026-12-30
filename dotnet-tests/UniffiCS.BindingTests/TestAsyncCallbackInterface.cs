/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */

using System.Threading.Tasks;
using uniffi.issue_165;

namespace UniffiCS.BindingTests;

class CSharpAsyncCallback : AsyncCallback
{
    public async Task<string> DoAsync(string v)
    {
        await Task.Yield();
        return v;
    }

    public async Task DoAsyncVoid(string v)
    {
        await Task.Yield();
    }

    public async Task<string> DoAsyncThrows(string v)
    {
        await Task.Yield();
        if (v == "throw") throw new AsyncCallbackException.Unexpected();
        return v;
    }

    public async Task DoAsyncVoidThrows(string v)
    {
        await Task.Yield();
        if (v == "throw") throw new AsyncCallbackException.Unexpected();
    }
}

class CSharpTokenCallback : TokenCallback
{
    public int Calls;

    public Task Take(CountedToken token)
    {
        System.Threading.Interlocked.Increment(ref Calls);
        token.Dispose();
        return Task.CompletedTask;
    }
}

public class TestAsyncCallbackInterface
{
    [Fact]
    public async Task TestAsyncReturn()
    {
        var cb = new CSharpAsyncCallback();
        var result = await Issue165Methods.CallDoAsync(cb, "hello");
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task TestAsyncVoid()
    {
        var cb = new CSharpAsyncCallback();
        await Issue165Methods.CallDoAsyncVoid(cb, "hello");
    }

    [Fact]
    public async Task TestAsyncThrows()
    {
        var cb = new CSharpAsyncCallback();
        await Assert.ThrowsAsync<AsyncCallbackException.Unexpected>(
            () => Issue165Methods.CallDoAsyncThrows(cb, "throw"));
    }

    [Fact]
    public async Task TestAsyncVoidThrows()
    {
        var cb = new CSharpAsyncCallback();
        await Assert.ThrowsAsync<AsyncCallbackException.Unexpected>(
            () => Issue165Methods.CallDoAsyncVoidThrows(cb, "throw"));
    }

    // Regression guard for the !_callbackInvoked guard in Async.cs MarkDropped.
    // The old code called Cts.Cancel() unconditionally; after Dispose() had already
    // run on the normal-completion path this threw ObjectDisposedException on every call.
    [Fact]
    public async Task TestNoObjectDisposedExceptionOnNormalCompletion()
    {
        var cb = new CSharpAsyncCallback();
        bool sawODE = false;
        System.EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> handler =
            (_, e) => { if (e.Exception is System.ObjectDisposedException) sawODE = true; };
        System.AppDomain.CurrentDomain.FirstChanceException += handler;
        try
        {
            var result = await Issue165Methods.CallDoAsync(cb, "hello");
            Assert.Equal("hello", result);
        }
        finally
        {
            System.AppDomain.CurrentDomain.FirstChanceException -= handler;
        }
        Assert.False(sawODE, "ObjectDisposedException was raised during normal async callback completion — MarkDropped guard may have regressed");
    }

    // Rust drops most of these futures before the thread pool starts their callbacks.
    [Fact]
    public void TestDroppedCallbackReleasesItsArguments()
    {
        var callback = new CSharpTokenCallback();
        Issue165Methods.StartAndDrop(callback, 1000);

        // A skipped callback leaves its arguments to the finalizer.
        System.Threading.SpinWait.SpinUntil(() => {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            return Issue165Methods.LiveTokens() == 0;
        }, System.TimeSpan.FromSeconds(30));
        Assert.Equal(0u, Issue165Methods.LiveTokens());
        Assert.True(callback.Calls < 1000, "a callback ran for every dropped future");
    }
}
