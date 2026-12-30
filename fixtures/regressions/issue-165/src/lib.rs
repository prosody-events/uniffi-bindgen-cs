/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */

use std::sync::atomic::{AtomicU32, Ordering};
use std::sync::Arc;
use std::task::{Context, Waker};

#[derive(Debug, thiserror::Error, uniffi::Error)]
pub enum AsyncCallbackError {
    #[error("Unexpected")]
    Unexpected,
}

#[uniffi::export(with_foreign)]
#[async_trait::async_trait]
pub trait AsyncCallback: Send + Sync {
    async fn do_async(&self, v: String) -> String;
    async fn do_async_void(&self, v: String);
    async fn do_async_throws(&self, v: String) -> Result<String, AsyncCallbackError>;
    async fn do_async_void_throws(&self, v: String) -> Result<(), AsyncCallbackError>;
}

#[uniffi::export]
pub async fn call_do_async(callback: Arc<dyn AsyncCallback>, v: String) -> String {
    callback.do_async(v).await
}

#[uniffi::export]
pub async fn call_do_async_void(callback: Arc<dyn AsyncCallback>, v: String) {
    callback.do_async_void(v).await
}

#[uniffi::export]
pub async fn call_do_async_throws(
    callback: Arc<dyn AsyncCallback>,
    v: String,
) -> Result<String, AsyncCallbackError> {
    callback.do_async_throws(v).await
}

#[uniffi::export]
pub async fn call_do_async_void_throws(
    callback: Arc<dyn AsyncCallback>,
    v: String,
) -> Result<(), AsyncCallbackError> {
    callback.do_async_void_throws(v).await
}

static LIVE_TOKENS: AtomicU32 = AtomicU32::new(0);

/// An argument that counts its live instances.
#[derive(uniffi::Object)]
pub struct CountedToken;

impl CountedToken {
    fn new() -> Arc<Self> {
        LIVE_TOKENS.fetch_add(1, Ordering::SeqCst);
        Arc::new(Self)
    }
}

impl Drop for CountedToken {
    fn drop(&mut self) {
        LIVE_TOKENS.fetch_sub(1, Ordering::SeqCst);
    }
}

#[uniffi::export]
pub fn live_tokens() -> u32 {
    LIVE_TOKENS.load(Ordering::SeqCst)
}

#[uniffi::export(with_foreign)]
#[async_trait::async_trait]
pub trait TokenCallback: Send + Sync {
    async fn take(&self, token: Arc<CountedToken>);
}

/// Starts `count` callbacks and drops each future right after its first poll.
#[uniffi::export]
pub fn start_and_drop(callback: Arc<dyn TokenCallback>, count: u32) {
    let mut context = Context::from_waker(Waker::noop());
    for _ in 0..count {
        let mut future = callback.take(CountedToken::new());
        let _ = future.as_mut().poll(&mut context);
    }
}

uniffi::setup_scaffolding!();
