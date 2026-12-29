"""WinWork Backend API - Flask Application Factory."""
import os
import logging
import time
from logging.handlers import RotatingFileHandler
from flask import Flask
from flask_cors import CORS
from flask_jwt_extended import JWTManager
from flask_migrate import Migrate
from datetime import timedelta
from sqlalchemy.exc import OperationalError, ProgrammingError

from .database import db
from .config import Config


jwt = JWTManager()
migrate = Migrate()


def create_app(config_class=None):
    """Create and configure the Flask application."""
    app = Flask(__name__)
    
    # Load configuration
    if config_class:
        app.config.from_object(config_class)
    else:
        app.config.from_object(Config)
    
    # Initialize extensions
    db.init_app(app)
    jwt.init_app(app)
    migrate.init_app(app, db)
    CORS(app, resources={r"/api/*": {"origins": "*"}})
    
    # Setup logging
    _setup_logging(app)
    
    # Register blueprints
    from .routes.auth import auth_bp
    from .routes.links import links_bp
    from .routes.tags import tags_bp
    from .routes.settings import settings_bp
    from .routes.notifications import notifications_bp
    from .routes.hotnav import hotnav_bp
    from .routes.apps import apps_bp
    from .routes.app_steps import app_steps_bp
    from .routes.app_triggers import app_triggers_bp
    from .routes.component_types import component_types_bp
    from .routes.component_instances import component_instances_bp
    from .routes.sync import sync_bp
    from .routes.admin import admin_bp
    from .routes.health import health_bp
    from .routes.monitoring import monitoring_bp
    from .routes.link_rules import link_rules_bp

    app.register_blueprint(auth_bp, url_prefix='/api/auth')
    app.register_blueprint(links_bp, url_prefix='/api/links')
    app.register_blueprint(tags_bp, url_prefix='/api/tags')
    app.register_blueprint(settings_bp, url_prefix='/api/settings')
    app.register_blueprint(notifications_bp, url_prefix='/api/notifications')
    app.register_blueprint(hotnav_bp, url_prefix='/api/hotnavs')
    app.register_blueprint(apps_bp, url_prefix='/api/apps')
    app.register_blueprint(app_steps_bp, url_prefix='/api/app-steps')
    app.register_blueprint(app_triggers_bp, url_prefix='/api/app-triggers')
    app.register_blueprint(component_types_bp, url_prefix='/api/component-types')
    app.register_blueprint(component_instances_bp, url_prefix='/api/component-instances')
    app.register_blueprint(sync_bp, url_prefix='/api/sync')
    app.register_blueprint(admin_bp, url_prefix='/api/admin')
    app.register_blueprint(health_bp, url_prefix='/api/health')
    app.register_blueprint(monitoring_bp, url_prefix='/api/monitoring')
    app.register_blueprint(link_rules_bp, url_prefix='/api/link-rules')
    
    # Initialize access logging middleware
    from .middleware import init_access_logging
    init_access_logging(app)
    
    # Create tables and seed admin user
    with app.app_context():
        _create_tables()
        _seed_admin_user(app)
    
    return app


def _create_tables():
    """Create missing tables. After an update all workers do this at once, and only one of them can win."""
    for attempt in range(5):
        try:
            db.create_all()
            return
        except (OperationalError, ProgrammingError):
            if attempt == 4:
                raise
            time.sleep(1)


def _setup_logging(app):
    """Configure application logging."""
    log_dir = os.path.join(os.path.dirname(os.path.dirname(__file__)), 'logs')
    os.makedirs(log_dir, exist_ok=True)
    
    file_handler = RotatingFileHandler(
        os.path.join(log_dir, 'winwork-api.log'),
        maxBytes=10 * 1024 * 1024,  # 10MB
        backupCount=5
    )
    file_handler.setFormatter(logging.Formatter(
        '%(asctime)s %(levelname)s: %(message)s [in %(pathname)s:%(lineno)d]'
    ))
    file_handler.setLevel(logging.INFO)
    app.logger.addHandler(file_handler)
    app.logger.setLevel(logging.INFO)
    app.logger.info('WinWork API starting up')


def _seed_admin_user(app):
    """Create default admin user if none exists."""
    from .models.user import User
    
    if User.query.filter_by(is_admin=True).first() is None:
        admin = User(
            username=app.config.get('ADMIN_USERNAME', 'admin'),
            email=app.config.get('ADMIN_EMAIL', 'admin@winwork.local'),
            is_admin=True,
            is_active=True
        )
        admin.set_password(app.config.get('ADMIN_PASSWORD', 'admin123'))
        db.session.add(admin)
        db.session.commit()
        app.logger.info(f'Admin user created: {admin.username}')
